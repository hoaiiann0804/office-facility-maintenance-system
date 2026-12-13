using InternalMaintenance.Persistence;
using InternalMaintenance.Identity.Domain;
using Microsoft.EntityFrameworkCore;

namespace InternalMaintenance.Identity.Infrastructure;

/// <summary>
/// Identity sở hữu dữ liệu mẫu Role/User. DepartmentId được lưu dạng scalar để Identity không
/// tham chiếu entity Organization; host chỉ bảo đảm Department đã seed trước khi gọi SeedUsersAsync.
/// </summary>
public static class IdentitySeedData
{
    public static async Task SeedRolesAsync(AppDbContext context)
    {
        await EnsureRoleAsync(context, "Admin");
        await EnsureRoleAsync(context, "Manager");
        await EnsureRoleAsync(context, "Staff");
        await EnsureRoleAsync(context, "Technician");
        await context.SaveChangesAsync();
    }

    public static async Task SeedUsersAsync(AppDbContext context, bool isProduction = false)
    {
        if (isProduction)
            await DisablePublicDemoAdminAsync(context);

        var adminRole = await context.Roles.FirstAsync(role => role.Name == "Admin");
        var managerRole = await context.Roles.FirstAsync(role => role.Name == "Manager");
        var staffRole = await context.Roles.FirstAsync(role => role.Name == "Staff");
        var technicianRole = await context.Roles.FirstAsync(role => role.Name == "Technician");

        var itDepartment = await context.Departments
            .FirstOrDefaultAsync(department => department.Name == "IT");
        var accountingDepartment = await context.Departments
            .FirstOrDefaultAsync(department => department.Name == "Accounting");

        // Các persona công khai chỉ được seed khi Host bật DemoMode; ở production thật,
        // SeedData không gọi nhánh này và sẽ vô hiệu hóa các tài khoản demo cũ.
        if (isProduction)
        {
            // Demo Admin là fixture riêng trong database demo, không dùng tài khoản Admin nội bộ.
            // EnsureDemoUserAsync tạo mật khẩu ngẫu nhiên không thể đăng nhập bằng password.
            await EnsureDemoUserAsync(context, "Demo Admin", "demo.admin@office.vn", adminRole.Id, null);
            await EnsureDemoUserAsync(context, "Demo Manager", "demo.manager@office.vn", managerRole.Id, itDepartment?.Id);
            await EnsureDemoUserAsync(context, "Demo Staff", "demo.staff@office.vn", staffRole.Id, accountingDepartment?.Id);
            await EnsureDemoUserAsync(context, "Demo Technician", "demo.tech@office.vn", technicianRole.Id, itDepartment?.Id);
        }
        else
        {
            var devTemporaryPassword = Environment.GetEnvironmentVariable("DevSeed__TemporaryPassword");
            if (!string.IsNullOrWhiteSpace(devTemporaryPassword))
            {
                await EnsureUserAsync(context, "System Admin", "admin@test.com", devTemporaryPassword, adminRole.Id, null);
                await EnsureUserAsync(context, "Manager Test", "manager@test.com", devTemporaryPassword, managerRole.Id, itDepartment?.Id);
                await EnsureUserAsync(context, "Staff Test", "staff@test.com", devTemporaryPassword, staffRole.Id, accountingDepartment?.Id);
                await EnsureUserAsync(context, "Technician Test", "technician@test.com", devTemporaryPassword, technicianRole.Id, itDepartment?.Id);
            }
        }

        await context.SaveChangesAsync();
    }

    /// <summary>Creates the explicitly configured first production administrator without storing credentials in source.</summary>
    public static async Task SeedProductionAdminAsync(
        AppDbContext context,
        string? fullName,
        string? email,
        string? temporaryPassword)
    {
        if (string.IsNullOrWhiteSpace(fullName) &&
            string.IsNullOrWhiteSpace(email) &&
            string.IsNullOrWhiteSpace(temporaryPassword))
            return;

        if (string.IsNullOrWhiteSpace(fullName) ||
            string.IsNullOrWhiteSpace(email) ||
            string.IsNullOrWhiteSpace(temporaryPassword))
            throw new InvalidOperationException(
                "Production bootstrap admin requires all three settings: AdminBootstrap:FullName, Email, and TemporaryPassword.");

        if (temporaryPassword.Length < 8)
            throw new InvalidOperationException("Production bootstrap admin temporary password must be at least 8 characters.");

        var normalizedEmail = email.Trim().ToLowerInvariant();
        var existingUser = await context.Users
            .FirstOrDefaultAsync(user => user.NormalizedEmail == normalizedEmail);
        if (existingUser is not null)
            return;

        var adminRole = await context.Roles.FirstAsync(role => role.Name == "Admin");
        context.Users.Add(new User
        {
            FullName = fullName.Trim(),
            Email = email.Trim(),
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(temporaryPassword),
            RoleId = adminRole.Id,
            IsActive = true,
            MustChangePassword = true,
            CreatedAt = DateTime.UtcNow
        });
        await context.SaveChangesAsync();
    }

    private static async Task EnsureRoleAsync(AppDbContext context, string roleName)
    {
        if (await context.Roles.AnyAsync(role => role.Name == roleName))
            return;

        context.Roles.Add(new Role { Name = roleName });
    }

    private static async Task EnsureUserAsync(
        AppDbContext context,
        string fullName,
        string email,
        string defaultPassword,
        int roleId,
        int? departmentId)
    {
        var user = await context.Users
            .FirstOrDefaultAsync(existingUser => existingUser.Email == email);

        if (user is null)
        {
            context.Users.Add(new User
            {
                FullName = fullName,
                Email = email,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(defaultPassword),
                RoleId = roleId,
                DepartmentId = departmentId,
                IsActive = true,
                // Development quick-login accounts are local fixtures; production demo personas use
                // the separate non-password session flow below.
                MustChangePassword = false,
                LastLoginAt = null,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = null
            });
            return;
        }

        // Giữ nguyên Id để các ticket cũ vẫn trỏ đúng user; chỉ bổ sung tên nếu dữ liệu cũ đang thiếu.
        user.FullName = string.IsNullOrWhiteSpace(user.FullName) ? fullName : user.FullName;
        user.RoleId = roleId;
        if (departmentId.HasValue)
            user.DepartmentId = departmentId;

        // Không mở khóa tài khoản Admin đã bị vô hiệu hóa. Chỉ hash lại mật khẩu cũ chưa được mã hóa.
        if (!IsBCryptHash(user.PasswordHash))
        {
            user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(defaultPassword);
        }

        // Đảm bảo tài khoản Quick Login không bị chặn bởi hộp thoại bắt buộc đổi mật khẩu khi demo.
        user.MustChangePassword = false;
        user.UpdatedAt = DateTime.UtcNow;
    }

    private static async Task EnsureDemoUserAsync(
        AppDbContext context,
        string fullName,
        string email,
        int roleId,
        int? departmentId)
    {
        var user = await context.Users.FirstOrDefaultAsync(candidate => candidate.Email == email);
        if (user is null)
        {
            context.Users.Add(new User
            {
                FullName = fullName,
                Email = email,
                // Demo identities cannot password-login; the demo-session endpoint issues short-lived
                // persona tokens only in the isolated demo deployment.
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(Guid.NewGuid().ToString("N")),
                RoleId = roleId,
                DepartmentId = departmentId,
                IsActive = true,
                MustChangePassword = false,
                CreatedAt = DateTime.UtcNow
            });
            return;
        }

        user.FullName = fullName;
        user.RoleId = roleId;
        user.DepartmentId = departmentId;
        user.IsActive = true;
        user.MustChangePassword = false;
        user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(Guid.NewGuid().ToString("N"));
        user.UpdatedAt = DateTime.UtcNow;

        // Legacy public demo credentials may have refresh tokens. Revoke them whenever demo fixtures
        // are initialized so only the new short-lived, explicitly marked demo sessions remain usable.
        var activeTokens = await context.RefreshTokens
            .Where(token => token.UserId == user.Id && !token.IsRevoked)
            .ToListAsync();
        foreach (var token in activeTokens)
        {
            token.IsRevoked = true;
            token.RevokedAt = DateTime.UtcNow;
        }
    }

    public static async Task DisablePublicDemoAdminAsync(AppDbContext context)
    {
        // Older demo databases may already contain the shared Admin account. Disable it and revoke
        // sessions instead of deleting it, so ticket/history relationships remain intact.
        await RetireDemoAccountsAsync(context, ["demo.admin@office.vn"]);
    }

    public static async Task DisablePublicDemoAccountsAsync(AppDbContext context)
    {
        await RetireDemoAccountsAsync(context,
        [
            "demo.admin@office.vn",
            "demo.manager@office.vn",
            "demo.staff@office.vn",
            "demo.tech@office.vn"
        ]);
    }

    private static async Task RetireDemoAccountsAsync(AppDbContext context, string[] emails)
    {
        var demoUsers = await context.Users
            .Where(user => emails.Contains(user.Email))
            .ToListAsync();
        if (demoUsers.Count == 0)
            return;

        var userIds = demoUsers.Select(user => user.Id).ToArray();
        foreach (var demoUser in demoUsers)
        {
            demoUser.IsActive = false;
            demoUser.PasswordHash = BCrypt.Net.BCrypt.HashPassword(Guid.NewGuid().ToString("N"));
            demoUser.UpdatedAt = DateTime.UtcNow;
        }
        var activeTokens = await context.RefreshTokens
            .Where(token => userIds.Contains(token.UserId) && !token.IsRevoked)
            .ToListAsync();
        foreach (var token in activeTokens)
        {
            token.IsRevoked = true;
            token.RevokedAt = DateTime.UtcNow;
        }
        await context.SaveChangesAsync();
    }

    private static bool IsBCryptHash(string? passwordHash) =>
        passwordHash is not null &&
        (passwordHash.StartsWith("$2a$") ||
         passwordHash.StartsWith("$2b$") ||
         passwordHash.StartsWith("$2y$"));
}
