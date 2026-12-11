using Google.Apis.Auth;
using InternalMaintenance.BuildingBlocks.Results;
using InternalMaintenance.Identity.Contracts;
using InternalMaintenance.Identity.Infrastructure.Features.Auth.Common;
using InternalMaintenance.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace InternalMaintenance.Identity.Infrastructure.Features.Auth.GoogleLogin;

/// <summary>
/// [VERTICAL SLICE: GOOGLE LOGIN - ĐĂNG NHẬP SSO QUA GOOGLE &amp; TỰ ĐỘNG CẤP PHÁT USER]
///
/// 1. LUỒNG ĐI DỮ LIỆU (REQUEST FLOW):
///    Client -> POST /api/auth/google (AuthController)
///           -> IAuthService.LoginWithGoogleAsync(request)
///           -> GoogleLoginHandler.HandleAsync(request)
///           -> Bước 1: Xác thực Google ID Token qua GoogleJsonWebSignature.ValidateAsync (kiểm tra Audience = Google:ClientId).
///           -> Bước 2: Mở Database Transaction. Tìm User theo Email trong bảng Users.
///           -> Bước 3:
///              + Nếu chưa có User: Tự động tạo mới User với Role = Staff và phòng ban mặc định lấy qua
///                IOrganizationDirectory.GetDefaultDepartmentIdAsync().
///              + Nếu đã có User: Kiểm tra IsActive (403 nếu bị khóa) và cập nhật LastLoginAt.
///           -> Bước 4: Phát hành JWT AccessToken + lưu RefreshToken và Commit Transaction.
///
/// 2. CÁCH GIẢI QUYẾT VẤN ĐỀ KHI TÁI CẤU TRÚC:
///    - Cô lập hoàn toàn phụ thuộc vào thư viện bên thứ 3 (`Google.Apis.Auth`) và `IConfiguration["Google:ClientId"]`
///      vào duy nhất Slice này. Các Slice xác thực khác không còn bị kéo theo dependency của Google SSO.
/// </summary>
public sealed class GoogleLoginHandler(
    AppDbContext db,
    IConfiguration configuration,
    AuthTokenIssuer tokenIssuer)
{
    public async Task<ServiceResult<LoginResponse>> HandleAsync(
        GoogleLoginRequest request,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.IdToken))
        {
            return ServiceResult<LoginResponse>.Fail(
                StatusCodes.Status400BadRequest,
                "Google ID token is required.");
        }

        GoogleJsonWebSignature.Payload payload;
        try
        {
            var clientId = configuration["Google:ClientId"];
            // Without a configured audience, accepting a valid Google token from any OAuth client
            // can provision an account in this application. Fail closed in every environment.
            if (string.IsNullOrWhiteSpace(clientId))
            {
                return ServiceResult<LoginResponse>.Fail(
                    StatusCodes.Status503ServiceUnavailable,
                    "Google sign-in is not configured.");
            }

            var settings = new GoogleJsonWebSignature.ValidationSettings
            {
                Audience = new[] { clientId },
                IssuedAtClockTolerance = TimeSpan.FromMinutes(5)
            };

            payload = await GoogleJsonWebSignature.ValidateAsync(request.IdToken, settings);
        }
        catch (InvalidJwtException ex)
        {
            return ServiceResult<LoginResponse>.Fail(
                StatusCodes.Status401Unauthorized,
                $"Invalid Google authentication token: {ex.Message}");
        }
        catch (Exception)
        {
            return ServiceResult<LoginResponse>.Fail(
                StatusCodes.Status401Unauthorized,
                "Google authentication verification failed.");
        }

        if (string.IsNullOrWhiteSpace(payload.Email))
        {
            return ServiceResult<LoginResponse>.Fail(
                StatusCodes.Status400BadRequest,
                "Email claim not provided by Google account.");
        }

        var email = payload.Email.Trim().ToLowerInvariant();

        var user = await db.Users
            .Include(u => u.Role)
            .FirstOrDefaultAsync(u => u.NormalizedEmail == email, cancellationToken);

        if (user is null)
        {
            // Google chỉ xác minh danh tính, không thay quyền của quản trị viên quyết định ai được vào hệ thống.
            return ServiceResult<LoginResponse>.Fail(
                StatusCodes.Status403Forbidden,
                "This Google account has not been provisioned. Contact your administrator.");
        }

        if (!user.IsActive)
        {
            return ServiceResult<LoginResponse>.Fail(
                StatusCodes.Status403Forbidden,
                "Your account has been deactivated. Please contact the administrator.");
        }

        user.LastLoginAt = DateTime.UtcNow;
        if (string.IsNullOrWhiteSpace(user.FullName) && !string.IsNullOrWhiteSpace(payload.Name))
            user.FullName = payload.Name;

        var response = await tokenIssuer.IssueLoginResponseAsync(user, cancellationToken);

        return ServiceResult<LoginResponse>.Success(response);
    }
}

