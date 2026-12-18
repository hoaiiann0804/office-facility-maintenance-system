namespace InternalMaintenance.Maintenance.Infrastructure;

public class ResendOptions
{
    public const string SectionName = "Resend";

    public string? ApiKey { get; set; }
    public string FromEmail { get; set; } = "no-reply@mail.shopmini.io.vn";
    public string FromName { get; set; } = "Maintenance System";
    public string? FallbackAdminEmail { get; set; } = "admin@shopmini.io.vn";
    public string? FallbackManagerEmail { get; set; } = "manager@shopmini.io.vn";
    public string? FallbackTechnicianEmail { get; set; } = "technician@shopmini.io.vn";
    public string? OperationsEmail { get; set; }
}

public sealed class EmailDeliveryOptions
{
    public const string SectionName = "EmailDelivery";
    public string Provider { get; set; } = "Resend";
}

public sealed class SmtpOptions
{
    public const string SectionName = "Smtp";
    public string? Host { get; set; }
    public int Port { get; set; } = 587;
    public string? Username { get; set; }
    public string? Password { get; set; }
    public string? FromAddress { get; set; }
    public string FromName { get; set; } = "Maintenance System";
    public bool EnableSsl { get; set; } = true;
}
