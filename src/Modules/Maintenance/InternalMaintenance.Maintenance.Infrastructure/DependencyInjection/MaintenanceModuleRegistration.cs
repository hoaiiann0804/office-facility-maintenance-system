using InternalMaintenance.Maintenance.Application;
using InternalMaintenance.Maintenance.Contracts;
using InternalMaintenance.Maintenance.Contracts.Reporting;
using InternalMaintenance.Maintenance.Infrastructure.Features.Dashboard;
using InternalMaintenance.Maintenance.Infrastructure.Features.Tickets.Common;
using InternalMaintenance.Maintenance.Infrastructure.Features.Tickets.GetTicketById;
using InternalMaintenance.Maintenance.Infrastructure.Features.Tickets.GetTicketComments;
using InternalMaintenance.Maintenance.Infrastructure.Features.Tickets.GetTicketHistory;
using InternalMaintenance.Maintenance.Infrastructure.Features.Tickets.GetTicketsPage;
using InternalMaintenance.Maintenance.Infrastructure.Reporting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace InternalMaintenance.Maintenance.Infrastructure.DependencyInjection;

/// <summary>
/// [ĐĂNG KÝ DI CHO VERTICAL SLICES CỦA MODULE MAINTENANCE (CORE)]
/// </summary>
public static class MaintenanceModuleRegistration
{
    public static IServiceCollection AddMaintenanceModule(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        // Write-side Vertical Slices & Stores
        services.AddScoped<ITicketStatusChangeStore, EfTicketStatusChangeStore>();
        services.AddScoped<ChangeTicketStatusHandler>();
        services.AddScoped<ITicketAssignmentStore, EfTicketAssignmentStore>();
        services.AddScoped<AssignMaintenanceTicketHandler>();
        services.AddScoped<ITicketUpdateStore, EfTicketUpdateStore>();
        services.AddScoped<UpdateMaintenanceTicketHandler>();
        services.AddScoped<ITicketCommentStore, EfTicketCommentStore>();
        services.AddScoped<CreateTicketCommentHandler>();
        services.AddScoped<ITicketCreationStore, EfTicketCreationStore>();
        services.AddScoped<CreateMaintenanceTicketHandler>();
        services.AddScoped<ITicketCodeGenerator, TicketCodeGenerator>();

        // Read-side Vertical Slices & Visibility Filter
        services.AddScoped<TicketVisibilityFilter>();
        services.AddScoped<GetTicketsPageHandler>();
        services.AddScoped<GetTicketByIdHandler>();
        services.AddScoped<GetTicketCommentsHandler>();
        services.AddScoped<GetTicketHistoryHandler>();
        services.AddScoped<GetMaintenanceDashboardHandler>();
        services.AddScoped<IDashboardSlaReader, DashboardSlaReader>();

        // Public Read Ports & Thin Façades
        services.AddScoped<IMaintenanceTicketReader>(sp =>
            ActivatorUtilities.CreateInstance<MaintenanceTicketReader>(sp));
        services.AddScoped<IMaintenanceTicketAccessChecker, MaintenanceTicketAccessChecker>();
        services.AddScoped<IMaintenanceTicketLookup, MaintenanceTicketLookup>();
        services.AddScoped<IMaintenanceDashboardReader>(sp =>
            ActivatorUtilities.CreateInstance<MaintenanceDashboardReader>(sp));

        // Reporting Read Stores owned by Maintenance
        services.AddScoped<ITechnicianPerformanceReadStore, EfTechnicianPerformanceReadStore>();
        services.AddScoped<ISlaComplianceReadStore, EfSlaComplianceReadStore>();
        services.AddScoped<IMaintenanceCostReadStore, EfMaintenanceCostReadStore>();
        services.AddScoped<ISlaOutboxFailureReader, SlaOutboxFailureReader>();
        services.AddScoped<ISlaOutboxRetryService, SlaOutboxRetryService>();

        // Transactional Outbox Email & SLA Monitor Background Worker
        services.AddOptions<EmailDeliveryOptions>()
            .Bind(configuration.GetSection(EmailDeliveryOptions.SectionName))
            .Validate(options => options.Provider is "Resend" or "Smtp",
                "EmailDelivery:Provider must be either 'Resend' or 'Smtp'.")
            .Validate(options => options.Provider.Equals("Smtp", StringComparison.OrdinalIgnoreCase)
                ? !string.IsNullOrWhiteSpace(configuration["Smtp:Host"]) &&
                  !string.IsNullOrWhiteSpace(configuration["Smtp:FromAddress"]) &&
                  (string.IsNullOrWhiteSpace(configuration["Smtp:Username"]) ||
                   !string.IsNullOrWhiteSpace(configuration["Smtp:Password"]))
                : !string.IsNullOrWhiteSpace(configuration["Resend:ApiKey"]),
                "Configure the selected email provider before starting the API.")
            .ValidateOnStart();
        services.AddOptions<ResendOptions>()
            .Bind(configuration.GetSection(ResendOptions.SectionName))
            .ValidateOnStart();
        services.AddOptions<SmtpOptions>()
            .Bind(configuration.GetSection(SmtpOptions.SectionName))
            .ValidateOnStart();
        services.AddHttpClient(ResendEmailService.HttpClientName, client =>
            client.Timeout = TimeSpan.FromSeconds(10));
        services.AddScoped<IEmailService>(sp =>
        {
            var provider = sp.GetRequiredService<IOptions<EmailDeliveryOptions>>().Value.Provider;
            var configuration = sp.GetRequiredService<IConfiguration>();
            if (provider.Equals("Smtp", StringComparison.OrdinalIgnoreCase))
            {
                var smtp = sp.GetRequiredService<IOptions<SmtpOptions>>().Value;
                if (string.IsNullOrWhiteSpace(smtp.Host) || string.IsNullOrWhiteSpace(smtp.FromAddress))
                    throw new OptionsValidationException(SmtpOptions.SectionName, typeof(SmtpOptions),
                        ["Smtp:Host and Smtp:FromAddress are required when EmailDelivery:Provider is Smtp."]);
                if (!string.IsNullOrWhiteSpace(smtp.Username) && string.IsNullOrWhiteSpace(smtp.Password))
                    throw new OptionsValidationException(SmtpOptions.SectionName, typeof(SmtpOptions),
                        ["Smtp:Password is required when Smtp:Username is set."]);
            }
            else if (string.IsNullOrWhiteSpace(configuration[$"{ResendOptions.SectionName}:ApiKey"]))
            {
                throw new OptionsValidationException(ResendOptions.SectionName, typeof(ResendOptions),
                    ["Resend:ApiKey is required when EmailDelivery:Provider is Resend."]);
            }

            return ActivatorUtilities.CreateInstance<ResendEmailService>(sp);
        });
        services.AddHostedService<SlaMonitorWorker>();

        return services;
    }
}
