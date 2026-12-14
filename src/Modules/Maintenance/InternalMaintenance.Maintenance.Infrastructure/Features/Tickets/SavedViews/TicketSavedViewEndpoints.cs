using System.Security.Claims;
using InternalMaintenance.BuildingBlocks.Security;
using InternalMaintenance.Maintenance.Contracts;
using InternalMaintenance.Maintenance.Domain;
using InternalMaintenance.Maintenance.Infrastructure.Features.Tickets.GetTicketsPage;
using InternalMaintenance.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace InternalMaintenance.Maintenance.Infrastructure.Features.Tickets.SavedViews;

/// <summary>
/// Saved view là cấu hình tìm ticket cá nhân; mọi truy vấn luôn gắn OwnerUserId lấy từ phiên đã xác thực.
/// </summary>
public static class TicketSavedViewEndpoints
{
    public static RouteGroupBuilder MapTicketSavedViewEndpoints(this RouteGroupBuilder group)
    {
        group.MapGet("/saved-views", GetAllAsync).WithName("GetTicketSavedViews");
        group.MapPost("/saved-views", CreateAsync).WithName("CreateTicketSavedView");
        group.MapPut("/saved-views/{id:int}", UpdateAsync).WithName("UpdateTicketSavedView");
        group.MapDelete("/saved-views/{id:int}", DeleteAsync).WithName("DeleteTicketSavedView");
        return group;
    }

    private static async Task<IResult> GetAllAsync(ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        var ownerId = user.GetRequiredUserId();
        var views = await db.TicketSavedViews.AsNoTracking()
            .Where(view => view.OwnerUserId == ownerId)
            .OrderBy(view => view.Name)
            .ToListAsync(ct);
        return Results.Ok(views.Select(ToResponse).ToList());
    }

    private static async Task<IResult> CreateAsync(
        TicketSavedViewRequest request,
        ClaimsPrincipal user,
        AppDbContext db,
        CancellationToken ct)
    {
        var validation = Validate(request);
        if (validation is not null) return Results.BadRequest(new { message = validation });
        var ownerId = user.GetRequiredUserId();
        var name = request.Name.Trim();
        if (await db.TicketSavedViews.AnyAsync(view => view.OwnerUserId == ownerId && view.Name == name, ct))
            return Results.Conflict(new { message = "A saved view with this name already exists." });

        var now = DateTime.UtcNow;
        var view = FromRequest(request, ownerId, name, now);
        db.TicketSavedViews.Add(view);
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/tickets/saved-views/{view.Id}", ToResponse(view));
    }

    private static async Task<IResult> UpdateAsync(
        int id,
        TicketSavedViewRequest request,
        ClaimsPrincipal user,
        AppDbContext db,
        CancellationToken ct)
    {
        var validation = Validate(request);
        if (validation is not null) return Results.BadRequest(new { message = validation });
        var ownerId = user.GetRequiredUserId();
        var view = await db.TicketSavedViews.FirstOrDefaultAsync(item => item.Id == id && item.OwnerUserId == ownerId, ct);
        if (view is null) return Results.NotFound();
        var name = request.Name.Trim();
        if (await db.TicketSavedViews.AnyAsync(item => item.OwnerUserId == ownerId && item.Id != id && item.Name == name, ct))
            return Results.Conflict(new { message = "A saved view with this name already exists." });

        ApplyRequest(view, request, name);
        view.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return Results.Ok(ToResponse(view));
    }

    private static async Task<IResult> DeleteAsync(
        int id,
        ClaimsPrincipal user,
        AppDbContext db,
        CancellationToken ct)
    {
        var ownerId = user.GetRequiredUserId();
        var view = await db.TicketSavedViews.FirstOrDefaultAsync(item => item.Id == id && item.OwnerUserId == ownerId, ct);
        if (view is null) return Results.NotFound();
        db.TicketSavedViews.Remove(view);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static string? Validate(TicketSavedViewRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Trim().Length > 80)
            return "Name is required and must be at most 80 characters.";
        if (request.Keyword?.Length > 200) return "Keyword must be at most 200 characters.";
        if (!TicketQueryRules.IsValidCreatedRange(request.CreatedFrom, request.CreatedTo))
            return "createdFrom must be earlier than createdTo (exclusive).";
        if (!string.IsNullOrWhiteSpace(request.Status) && !new[]
            { TicketStatuses.Pending, TicketStatuses.Assigned, TicketStatuses.InProgress, TicketStatuses.WaitingForVendor,
              TicketStatuses.Resolved, TicketStatuses.Closed, TicketStatuses.Cancelled }
            .Contains(request.Status, StringComparer.OrdinalIgnoreCase)) return "Unsupported ticket status.";
        if (!string.IsNullOrWhiteSpace(request.Priority) && !new[]
            { TicketPriorities.Low, TicketPriorities.Medium, TicketPriorities.High, TicketPriorities.Critical }
            .Contains(request.Priority, StringComparer.OrdinalIgnoreCase)) return "Unsupported ticket priority.";
        if (!string.IsNullOrWhiteSpace(request.SlaStatus) && !new[]
            { SlaPolicy.InSLA, SlaPolicy.NearBreach, SlaPolicy.Breached, SlaPolicy.MetSLA, SlaPolicy.MissedSLA, SlaPolicy.Paused }
            .Contains(request.SlaStatus, StringComparer.OrdinalIgnoreCase)) return "Unsupported SLA status.";
        if (!TicketQueryRules.IsValidSort(request.SortBy, request.SortDirection))
            return "Unsupported ticket sort field or direction.";
        return null;
    }

    private static TicketSavedView FromRequest(TicketSavedViewRequest request, int ownerId, string name, DateTime now)
    {
        var view = new TicketSavedView { OwnerUserId = ownerId, CreatedAt = now, UpdatedAt = now };
        ApplyRequest(view, request, name);
        return view;
    }

    private static void ApplyRequest(TicketSavedView view, TicketSavedViewRequest request, string name)
    {
        view.Name = name;
        view.Keyword = string.IsNullOrWhiteSpace(request.Keyword) ? null : request.Keyword.Trim();
        view.Status = Normalize(request.Status, TicketStatuses.Pending, TicketStatuses.Assigned, TicketStatuses.InProgress,
            TicketStatuses.WaitingForVendor, TicketStatuses.Resolved, TicketStatuses.Closed, TicketStatuses.Cancelled);
        view.Priority = Normalize(request.Priority, TicketPriorities.Low, TicketPriorities.Medium,
            TicketPriorities.High, TicketPriorities.Critical);
        view.SlaStatus = Normalize(request.SlaStatus, SlaPolicy.InSLA, SlaPolicy.NearBreach, SlaPolicy.Breached,
            SlaPolicy.MetSLA, SlaPolicy.MissedSLA, SlaPolicy.Paused);
        view.CreatedFrom = request.CreatedFrom;
        view.CreatedTo = request.CreatedTo;
        view.SortBy = (request.SortBy ?? "createdAt").Trim().ToLowerInvariant() switch
        {
            "dueat" => "dueAt",
            "priority" => "priority",
            "status" => "status",
            _ => "createdAt"
        };
        view.SortDirection = string.Equals(request.SortDirection, "asc", StringComparison.OrdinalIgnoreCase) ? "asc" : "desc";
    }

    private static string? Normalize(string? value, params string[] allowed) =>
        string.IsNullOrWhiteSpace(value) ? null : allowed.FirstOrDefault(item => item.Equals(value, StringComparison.OrdinalIgnoreCase));

    private static TicketSavedViewResponse ToResponse(TicketSavedView view) => new(
        view.Id, view.Name, view.Keyword, view.Status, view.Priority, view.SlaStatus,
        view.CreatedFrom, view.CreatedTo, view.SortBy, view.SortDirection, view.CreatedAt, view.UpdatedAt);
}
