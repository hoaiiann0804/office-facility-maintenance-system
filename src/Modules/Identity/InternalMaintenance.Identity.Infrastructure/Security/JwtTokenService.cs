
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using InternalMaintenance.Identity.Domain;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;

namespace InternalMaintenance.Identity.Infrastructure;

public class JwtTokenService
{
    //Dùng để đọc Jwt: Key , Jwt: Issuer, Jwt: Audience
    // và Jwt: ExpiresInMinutes từ cofiguration. 
    private readonly IConfiguration _configuration;
    public JwtTokenService(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    //Nhận user đã được xác thực email/password thành công
    // Tạo Jwt access token cho user đó 
    public string GenerateAccessToken(User user)
        => GenerateAccessToken(user, null, false);

    /// <summary>
    /// Demo sessions use the same identity claims as normal sessions so existing authorization
    /// and department scoping work, while a marker lets privileged flows reject demo identities.
    /// </summary>
    public string GenerateDemoAccessToken(User user, int lifetimeMinutes)
        => GenerateAccessToken(user, lifetimeMinutes, true);

    private string GenerateAccessToken(User user, int? lifetimeMinutes, bool isDemoSession)
    {
        var jwtKey = _configuration["Jwt:Key"];
        //Định danh của Server tạo ra cái Token này
        var issuer = _configuration["Jwt:Issuer"];
        //Định danh của Client/ứng dụng được phép sử dụng Token này
        //Nó xác định xem "Tấm vé này dành cho ai và được dùng ở đâu"
        var audience = _configuration["Jwt:Audience"];

        if (string.IsNullOrWhiteSpace(jwtKey))
        {
            throw new InvalidOperationException("JWT key is missing");
        }

        if (user.Role is null)
        {
            throw new InvalidOperationException(
                "User role must be loaded before generating JWT"
            );
        }
        //Claims là các thông tin được nhúng token
        //Không đưa password hoặc PasswordHash vào đây 
        var claims = new List<Claim> {
             //Claim chuẩn JWT: token thuộc về user nào 
            new (
                JwtRegisteredClaimNames.Sub,
                user.Id.ToString()
             ),
             // Clam chuẩn .NET , thuận tiện lấy userId
             // Thông qua HttpContext.User.

             new(
                ClaimTypes.NameIdentifier,
                user.Id.ToString()
             ),
             new(
                ClaimTypes.Email,
                user.Email
             ),
             new(
                ClaimTypes.Name,
                user.FullName
             ),
             //Cho phép dùng [Authorize(Role="Admin")]
             new(
                ClaimTypes.Role,
                user.Role.Name
             ),
             // Custom claim phục vụ quy trình bắt buộc 
             // Đổi temporary password khi login lần đầu 
             new (
                "mustChangePassword",
                user.MustChangePassword.ToString()
             ),

             //Id riêng của token 
             new(
                JwtRegisteredClaimNames.Jti,
                Guid.NewGuid().ToString()
             )
        };
        if (isDemoSession)
        {
            claims.Add(new Claim("demoSession", "true"));
        }
        if (user.DepartmentId.HasValue)
        {
            claims.Add(
                new Claim(
                    "departmentId",
                    user.DepartmentId.Value.ToString()
                )
            );
        }
        //Chuyển secret từ string thành byte[]
        //Để dùng cho thuật toán ký
        var signingKey = new SymmetricSecurityKey(
            Encoding.UTF8.GetBytes(jwtKey)
        );

        //Kết hợp key và thuật toán HMAC SHA-256
        var signingCredentials = new SigningCredentials(
            signingKey,
            SecurityAlgorithms.HmacSha256
        );

        var configuredMinutes = int.TryParse(
            _configuration["Jwt:ExpiresInMinutes"],
            out var configuredLifetimeMinutes
        ) ? configuredLifetimeMinutes : 15;
        var expiresInMinutes = lifetimeMinutes ?? configuredMinutes;

        // Tạo object JWT với issuer, audience,
        // claims, thời gian hết hạn và chữ ký
        var token = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: claims,
            expires: DateTime.UtcNow.AddMinutes(expiresInMinutes),
            signingCredentials: signingCredentials
        );

        // Chuyển JwtSecurity object thành chuỗi JWT
        return new JwtSecurityTokenHandler().WriteToken(token);

    }


    public string GenerateRefreshToken()
    {
        // Sinh 64 bytes ngẫu nhiên bằng Cryptographically Secure Random
        var randomBytes = RandomNumberGenerator.GetBytes(64);

        // Chuyển sang Base64 để lưu DB và gửi cho client
        return Convert.ToBase64String(randomBytes);
    }

    // Chỉ lưu SHA-256 của bearer token; nếu DB bị lộ, digest không thể dùng trực tiếp để refresh.
    public static string HashRefreshToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    public int GetAccessTokenLifeTime()
    {
        return int.TryParse(
       _configuration["Jwt:ExpiresInMinutes"],
       out var configuredMinutes)
           ? configuredMinutes
           : 15;
    }

    public int GetRefreshTokenLifeTime()
    {
        return int.TryParse(
       _configuration["Jwt:RefreshTokenExpiresInDays"],
       out var configuredDays)
           ? configuredDays
           : 7;
    }
}
