using System.Security.Claims;
using System.Text.Json;
using ClosedXML.Excel;
using InternalMaintenance.Api.Modules.Dashboard;
using InternalMaintenance.Api.Services;
using InternalMaintenance.Assets.Contracts;
using InternalMaintenance.Assets.Infrastructure;
using InternalMaintenance.Identity.Contracts;
using InternalMaintenance.Identity.Infrastructure;
using InternalMaintenance.Maintenance.Contracts;
using InternalMaintenance.Maintenance.Domain;
using InternalMaintenance.Maintenance.Infrastructure;
using InternalMaintenance.Maintenance.Infrastructure.Features.Dashboard;
using InternalMaintenance.Maintenance.Infrastructure.Features.Tickets.Common;
using InternalMaintenance.Maintenance.Infrastructure.Reporting;
using InternalMaintenance.Organization.Contracts;
using InternalMaintenance.Organization.Infrastructure;
using InternalMaintenance.Persistence;
using InternalMaintenance.Reporting.Contracts;
using InternalMaintenance.Reporting.Infrastructure;
using InternalMaintenance.Reporting.Infrastructure.Features.GetSlaComplianceReport;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Api.IntegrationTests;

public sealed class DashboardSlaTests(ConcurrencySqlServerFixture fixture) : IClassFixture<ConcurrencySqlServerFixture>
{
    private static readonly DateTime Start = new(2026, 1, 1, 9, 0, 0, DateTimeKind.Utc);

    private sealed class AdminContext : IReportActorContext
    {
        public string Role => "Admin";
        public int? DepartmentId => null;
    }

    private static DashboardSlaReader Reader(AppDbContext db) =>
        new(db, new TicketVisibilityFilter(new IdentityUserDirectory(db), new EquipmentTicketContextReader(db)));

    // Exercise the mapped Minimal API and JSON contract using a test principal, without opening a network port.
    private static async Task<JsonElement> SummaryResponseAsync(AppDbContext db, MaintenanceTicketActor actor)
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddSingleton(db);
        builder.Services.AddSingleton<IIdentityUserDirectory, IdentityUserDirectory>();
        builder.Services.AddSingleton<IOrganizationDirectory, OrganizationDirectory>();
        builder.Services.AddSingleton<IEquipmentDashboardReader, EquipmentDashboardReader>();
        builder.Services.AddSingleton<IEquipmentTicketContextReader, EquipmentTicketContextReader>();
        builder.Services.AddSingleton<TicketVisibilityFilter>();
        builder.Services.AddSingleton<IDashboardSlaReader, DashboardSlaReader>();
        builder.Services.AddSingleton<IMaintenanceDashboardReader>(new MaintenanceDashboardReader(db));
        builder.Services.AddSingleton<CurrentUserService>();
        var context = new DefaultHttpContext();
        context.User = new ClaimsPrincipal(new ClaimsIdentity([
            new Claim(ClaimTypes.NameIdentifier, actor.UserId.ToString()),
            new Claim(ClaimTypes.Role, actor.Role),
            new Claim("departmentId", actor.DepartmentId?.ToString() ?? "")
        ], "Test"));
        builder.Services.AddSingleton<IHttpContextAccessor>(new TestAccessor(context));
        await using var app = builder.Build();
        app.MapDashboardEndpoints();
        var endpoint = ((IEndpointRouteBuilder)app).DataSources.SelectMany(source => source.Endpoints)
            .Single(item => item.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName == "GetDashboardSummary");
        context.RequestServices = app.Services;
        context.Request.Method = "GET";
        using var body = new MemoryStream();
        context.Response.Body = body;
        await endpoint.RequestDelegate!(context);
        Assert.Equal(StatusCodes.Status200OK, context.Response.StatusCode);
        return JsonSerializer.Deserialize<JsonElement>(body.ToArray());
    }

    private sealed class TestAccessor(HttpContext context) : IHttpContextAccessor
    {
        public HttpContext? HttpContext { get; set; } = context;
    }

    private sealed record Sample(int Owner, int Team, int Staff, int Other, int Tech, int Support, int Reviewer,
        int Shared, int Local, int Extra);

    private static async Task<Sample> SeedAsync(AppDbContext db)
    {
        await db.Database.EnsureCreatedAsync();
        var owner = new Department { Name = "Office" };
        var team = new Department { Name = "Repair", IsMaintenanceTeam = true };
        var role = new Role { Name = "Staff" };
        var techRole = new Role { Name = "Technician" };
        var managerRole = new Role { Name = "Manager" };
        db.AddRange(owner, team, role, techRole, managerRole);
        await db.SaveChangesAsync();

        User Person(string name, Department department, Role userRole) => new()
        {
            FullName = name, Email = $"{name}@example.test", PasswordHash = "test",
            DepartmentId = department.Id, RoleId = userRole.Id, IsActive = true
        };
        Equipment Asset(string code, Department department) => new()
        {
            Code = code, Name = code, DepartmentId = department.Id,
            MaintenanceDepartmentId = team.Id, Status = "Active"
        };
        var requester = Person("Requester", owner, role);
        var other = Person("Other", team, role);
        var primary = Person("Primary", team, techRole);
        var support = Person("Support", team, techRole);
        var reviewer = Person("Reviewer", team, managerRole);
        var shared = Asset("EQ1", owner);
        var local = Asset("EQ2", team);
        var extra = Asset("EQ3", team);
        db.AddRange(requester, other, primary, support, reviewer, shared, local, extra);
        await db.SaveChangesAsync();
        return new(owner.Id, team.Id, requester.Id, other.Id, primary.Id, support.Id, reviewer.Id,
            shared.Id, local.Id, extra.Id);
    }

    [Fact]
    public async Task Summary_includes_older_tickets_and_matches_report_and_excel()
    {
        await using var db = new AppDbContext(fixture.CreateOptions("DashboardTotals"));
        var data = await SeedAsync(db);
        var reader = Reader(db);
        var admin = new MaintenanceTicketActor(1, "Admin", null);
        Assert.Null((await reader.GetAsync(admin, default)).ComplianceRate);

        var overdue = MaintenanceTicket.Create("OVER", "Printer", "Issue", data.Shared, data.Staff, "High", Start.AddDays(-1));
        overdue.Assign(data.Tech, null);
        overdue.Start(Start);
        var paused = MaintenanceTicket.Create("WAIT", "Printer", "Issue", data.Local, data.Staff, "High", Start);
        paused.Assign(data.Tech, null);
        paused.SendToVendor(Start);
        db.AddRange(overdue, paused);
        for (var i = 0; i < 120; i++)
        {
            var created = Start.AddMinutes(i);
            var ticket = MaintenanceTicket.Create($"T-{i}", "Printer", "Issue", data.Extra, data.Staff, "High", created);
            ticket.Assign(data.Tech, null);
            ticket.Start(created);
            ticket.Resolve("Fixed", created.AddHours(i < 20 ? 9 : 8));
            ticket.Close(created.AddHours(10));
            db.Add(ticket);
        }
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var result = await reader.GetAsync(admin, default);
        Assert.Equal(new DashboardSlaSummary(100, 20, 1, 0), result);
        Assert.Equal(83.3, result.ComplianceRate);
        Assert.Empty(db.ChangeTracker.Entries());

        var response = await SummaryResponseAsync(db, admin);
        Assert.Equal(122, response.GetProperty("totalTickets").GetInt32());
        Assert.Equal(result, response.GetProperty("sla").Deserialize<DashboardSlaSummary>(JsonSerializerOptions.Web));
        Assert.Equal(83.3, response.GetProperty("sla").GetProperty("complianceRate").GetDouble());

        var report = await new GetSlaComplianceReportHandler(new EfSlaComplianceReadStore(db), new AdminContext())
            .HandleAsync(new ReportFilterQuery());
        Assert.Equal(result.MetSlaCount, report.MetSlaCount);
        Assert.Equal(result.MissedSlaCount, report.MissedSlaCount);
        Assert.Equal(result.BreachedActiveCount, report.BreachedActiveCount);
        Assert.Equal(result.ComplianceRate, report.OverallComplianceRate);
        var bytes = new ReportExportService().ExportAllReportsToExcel([], report, new(), new());
        using var workbook = new XLWorkbook(new MemoryStream(bytes));
        var sheet = workbook.Worksheet("Tuân Thủ SLA");
        Assert.Equal(100, sheet.Cell("B5").GetDouble());
        Assert.Equal(20, sheet.Cell("B6").GetDouble());
        Assert.Equal(0.833, sheet.Cell("B7").GetDouble(), 6);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Pending_is_counted_once_until_last_decision(bool approve)
    {
        await using var db = new AppDbContext(fixture.CreateOptions($"DashboardReview{approve}"));
        var data = await SeedAsync(db);
        var ticket = MaintenanceTicket.Create("REV", "Printer", "Issue", data.Shared, data.Staff, "High", Start);
        ticket.Assign(data.Tech, null);
        db.Add(ticket);
        await db.SaveChangesAsync();
        var pauses = new List<TicketSlaPause>();
        foreach (var hour in new[] { 1, 4 })
        {
            var sent = Start.AddHours(hour);
            ticket.SendToVendor(sent);
            var pause = TicketSlaPause.Start(ticket.Id, "VendorRepair", "Repair", data.Tech, sent);
            var end = sent.AddHours(1);
            ticket.ReturnFromVendor(end, pause.Close(end));
            db.Add(pause);
            pauses.Add(pause);
        }
        ticket.Resolve("Fixed", Start.AddHours(9.5));
        await db.SaveChangesAsync();
        var reader = Reader(db);
        Task<DashboardSlaSummary> Read() => reader.GetAsync(new(data.Staff, "Staff", data.Owner), default);
        Assert.Equal(new DashboardSlaSummary(0, 0, 0, 1), await Read());
        var now = Start.AddHours(11);
        pauses[0].Approve(data.Reviewer, now);
        ticket.ApproveVendorSlaPause(60);
        await db.SaveChangesAsync();
        Assert.Equal(new DashboardSlaSummary(0, 0, 0, 1), await Read());
        if (approve)
        {
            pauses[1].Approve(data.Reviewer, now);
            ticket.ApproveVendorSlaPause(60);
        }
        else
        {
            pauses[1].Reject(data.Reviewer, now, "Excluded");
            ticket.RejectVendorSlaPause(60, now);
        }
        await db.SaveChangesAsync();
        Assert.Equal(approve ? 100d : 0d, (await Read()).ComplianceRate);
    }

    [Fact]
    public async Task Summary_follows_ticket_visibility_for_owners_maintenance_requesters_and_support()
    {
        await using var db = new AppDbContext(fixture.CreateOptions("DashboardScope"));
        var data = await SeedAsync(db);
        void Add(string code, int equipmentId, int creator, int tech, int? support, int hours)
        {
            var t = MaintenanceTicket.Create(code, "Printer", "Issue", equipmentId, creator, "High", Start);
            t.Assign(tech, support);
            t.Start(Start);
            t.Resolve("Fixed", Start.AddHours(hours));
            t.Close(Start.AddHours(10));
            db.Add(t);
        }
        Add("A", data.Shared, data.Other, data.Tech, data.Support, 8);
        Add("B", data.Local, data.Staff, data.Support, null, 9);
        Add("C", data.Local, data.Other, data.Support, null, 9);
        await db.SaveChangesAsync();
        var reader = Reader(db);
        Task<DashboardSlaSummary> Read(int id, string name, int dept) => reader.GetAsync(new(id, name, dept), default);
        Assert.Equal(new DashboardSlaSummary(1, 2, 0, 0), await Read(80, "Admin", data.Owner));
        Assert.Equal(new DashboardSlaSummary(1, 1, 0, 0), await Read(81, "Manager", data.Owner));
        Assert.Equal(new DashboardSlaSummary(1, 2, 0, 0), await Read(data.Reviewer, "Manager", data.Team));
        Assert.Equal(new DashboardSlaSummary(0, 1, 0, 0), await Read(data.Staff, "Staff", data.Owner));
        Assert.Equal(new DashboardSlaSummary(1, 0, 0, 0), await Read(data.Tech, "Technician", data.Team));
        Assert.Equal(new DashboardSlaSummary(1, 2, 0, 0), await Read(data.Support, "Technician", data.Team));
        Assert.Equal(new DashboardSlaSummary(0, 0, 0, 0), await Read(99, "Technician", data.Team));
        var response = await SummaryResponseAsync(db, new(data.Support, "Technician", data.Team));
        Assert.Equal(2, response.GetProperty("totalTickets").GetInt32());
        Assert.Equal(1, response.GetProperty("sla").GetProperty("metSlaCount").GetInt32());
        Assert.Equal(2, response.GetProperty("sla").GetProperty("missedSlaCount").GetInt32());
    }
}
