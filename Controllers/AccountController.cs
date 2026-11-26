using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using PTPMQL_MVC.Services;
using PTPMQL_MVC.ViewModels;

namespace PTPMQL_MVC.Controllers;

public sealed class AccountController(
    UserManager<IdentityUser> userManager,
    SignInManager<IdentityUser> signInManager,
    IEmailSender emailSender,
    ILogger<AccountController> logger) : Controller
{
    [AllowAnonymous]
    [HttpGet]
    public IActionResult Register() => View();

    [AllowAnonymous]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Register(RegisterViewModel model)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var user = new IdentityUser
        {
            UserName = model.Email,
            Email = model.Email,
            LockoutEnabled = true
        };
        var createResult = await userManager.CreateAsync(user, model.Password);
        if (!createResult.Succeeded)
        {
            if (createResult.Errors.Any(error =>
                error.Code is "DuplicateEmail" or "DuplicateUserName"))
            {
                ModelState.AddModelError(
                    string.Empty,
                    "Không thể hoàn tất đăng ký với thông tin này. Hãy thử đăng nhập hoặc đặt lại mật khẩu.");
            }
            else
            {
                AddIdentityErrors(createResult);
            }

            return View(model);
        }

        var roleResult = await userManager.AddToRoleAsync(user, "Student");
        if (!roleResult.Succeeded)
        {
            var deleteResult = await userManager.DeleteAsync(user);
            if (!deleteResult.Succeeded)
            {
                throw new InvalidOperationException(
                    "Không thể gán role Student hoặc hoàn tác tài khoản đăng ký: " +
                    string.Join("; ", deleteResult.Errors.Select(error => error.Description)));
            }

            AddIdentityErrors(roleResult);
            return View(model);
        }

        try
        {
            await SendEmailConfirmationAsync(user);
            TempData["AccountMessage"] =
                "Tài khoản đã được tạo. Hãy kiểm tra email để xác thực trước khi đăng nhập.";
        }
        catch (EmailConfigurationException)
        {
            logger.LogWarning("Chưa cấu hình SMTP; không thể gửi email xác minh cho tài khoản mới.");
            TempData["AccountMessage"] =
                "Tài khoản đã được tạo nhưng email xác minh chưa gửi được. Hãy cấu hình SMTP rồi yêu cầu gửi lại email.";
        }
        catch (EmailDeliveryException exception)
        {
            logger.LogError(exception, "Không gửi được email xác minh tài khoản mới.");
            TempData["AccountMessage"] =
                "Tài khoản đã được tạo nhưng email xác minh chưa gửi được. Hãy thử gửi lại sau.";
        }

        return RedirectToAction(nameof(RegistrationConfirmation));
    }

    [AllowAnonymous]
    [HttpGet]
    public IActionResult RegistrationConfirmation() => View();

    [AllowAnonymous]
    [HttpGet]
    public IActionResult Login(string? returnUrl = null)
    {
        return View(new LoginViewModel { ReturnUrl = returnUrl });
    }

    [AllowAnonymous]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(LoginViewModel model)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var result = await signInManager.PasswordSignInAsync(
            model.Email,
            model.Password,
            model.RememberMe,
            lockoutOnFailure: true);

        if (result.Succeeded)
        {
            return LocalRedirect(GetSafeReturnUrl(model.ReturnUrl));
        }

        if (result.IsLockedOut)
        {
            ModelState.AddModelError(string.Empty, "Tài khoản tạm thời bị khóa do đăng nhập sai nhiều lần.");
        }
        else if (result.IsNotAllowed)
        {
            ModelState.AddModelError(string.Empty, "Vui lòng xác thực email trước khi đăng nhập.");
            ViewBag.Email = model.Email;
        }
        else
        {
            ModelState.AddModelError(string.Empty, "Email hoặc mật khẩu không chính xác.");
        }

        return View(model);
    }

    [Authorize]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await signInManager.SignOutAsync();
        return RedirectToAction("Index", "Home");
    }

    [AllowAnonymous]
    [HttpGet]
    public async Task<IActionResult> ConfirmEmail(string? userId, string? token)
    {
        if (string.IsNullOrWhiteSpace(userId) || string.IsNullOrWhiteSpace(token))
        {
            return View("ConfirmEmail", false);
        }

        var user = await userManager.FindByIdAsync(userId);
        if (user is null)
        {
            return View("ConfirmEmail", false);
        }

        var result = await userManager.ConfirmEmailAsync(user, token);
        return View("ConfirmEmail", result.Succeeded);
    }

    [AllowAnonymous]
    [HttpGet]
    public IActionResult ResendConfirmation() => View(new ResendConfirmationViewModel());

    [AllowAnonymous]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ResendConfirmation(ResendConfirmationViewModel model)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var user = await userManager.FindByEmailAsync(model.Email);
        if (user is not null && !user.EmailConfirmed)
        {
            try
            {
                await SendEmailConfirmationAsync(user);
            }
            catch (EmailConfigurationException exception)
            {
                logger.LogWarning(exception, "SMTP chưa được cấu hình để gửi lại email xác minh.");
            }
            catch (EmailDeliveryException exception)
            {
                logger.LogError(exception, "Không gửi được email xác minh.");
            }
        }

        TempData["AccountMessage"] =
            "Nếu tài khoản tồn tại và chưa xác thực, hướng dẫn xác minh sẽ được gửi đến email đã đăng ký.";
        return RedirectToAction(nameof(RegistrationConfirmation));
    }

    [AllowAnonymous]
    [HttpGet]
    public IActionResult ForgotPassword() => View();

    [AllowAnonymous]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ForgotPassword(ForgotPasswordViewModel model)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var user = await userManager.FindByEmailAsync(model.Email);
        if (user is not null && user.EmailConfirmed)
        {
            try
            {
                var token = await userManager.GeneratePasswordResetTokenAsync(user);
                var callbackUrl = Url.ActionLink(
                    nameof(ResetPassword),
                    values: new { email = user.Email, token });
                if (callbackUrl is not null)
                {
                    await SendLinkAsync(
                        user.Email!,
                        "Đặt lại mật khẩu",
                        callbackUrl,
                        "Đặt lại mật khẩu",
                        HttpContext.RequestAborted);
                }
            }
            catch (EmailConfigurationException exception)
            {
                logger.LogWarning(exception, "SMTP chưa được cấu hình để gửi email đặt lại mật khẩu.");
            }
            catch (EmailDeliveryException exception)
            {
                logger.LogError(exception, "Không gửi được email đặt lại mật khẩu.");
            }
        }

        ViewBag.StatusMessage =
            "Nếu email đã đăng ký và được xác thực, hướng dẫn đặt lại mật khẩu sẽ được gửi đến hộp thư.";
        return View();
    }

    [AllowAnonymous]
    [HttpGet]
    public IActionResult ResetPassword(string? email, string? token)
    {
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(token))
        {
            return BadRequest();
        }

        return View(new ResetPasswordViewModel { Email = email, Token = token });
    }

    [AllowAnonymous]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ResetPassword(ResetPasswordViewModel model)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var user = await userManager.FindByEmailAsync(model.Email);
        if (user is null)
        {
            ModelState.AddModelError(string.Empty, "Liên kết đặt lại mật khẩu không hợp lệ hoặc đã hết hạn.");
            return View(model);
        }

        var result = await userManager.ResetPasswordAsync(user, model.Token, model.Password);
        if (result.Succeeded)
        {
            TempData["AccountMessage"] = "Đặt lại mật khẩu thành công. Bạn có thể đăng nhập.";
            return RedirectToAction(nameof(Login));
        }

        AddIdentityErrors(result);
        return View(model);
    }

    [Authorize]
    [HttpGet]
    public IActionResult ChangePassword() => View(new ChangePasswordViewModel());

    [Authorize]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ChangePassword(ChangePasswordViewModel model)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var user = await userManager.GetUserAsync(User);
        if (user is null)
        {
            await signInManager.SignOutAsync();
            return Challenge();
        }

        var result = await userManager.ChangePasswordAsync(
            user,
            model.CurrentPassword,
            model.NewPassword);
        if (!result.Succeeded)
        {
            AddIdentityErrors(result);
            return View(model);
        }

        await signInManager.RefreshSignInAsync(user);
        TempData["AccountMessage"] = "Đổi mật khẩu thành công.";
        return RedirectToAction(nameof(ChangePassword));
    }

    [Authorize]
    [HttpGet]
    public IActionResult ChangeEmail() => View(new ChangeEmailViewModel());

    [Authorize]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ChangeEmail(ChangeEmailViewModel model)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var user = await userManager.GetUserAsync(User);
        if (user is null)
        {
            await signInManager.SignOutAsync();
            return Challenge();
        }

        if (string.Equals(user.Email, model.NewEmail, StringComparison.OrdinalIgnoreCase))
        {
            ModelState.AddModelError(nameof(model.NewEmail), "Email mới phải khác email hiện tại.");
            return View(model);
        }

        var token = await userManager.GenerateChangeEmailTokenAsync(user, model.NewEmail);
        var callbackUrl = Url.ActionLink(
            nameof(ConfirmNewEmail),
            values: new { userId = user.Id, email = model.NewEmail, token });
        if (callbackUrl is null)
        {
            ModelState.AddModelError(string.Empty, "Không thể tạo liên kết xác thực email.");
            return View(model);
        }

        try
        {
            await SendLinkAsync(
                model.NewEmail,
                "Xác nhận email mới",
                callbackUrl,
                "Xác nhận email mới",
                HttpContext.RequestAborted);
        }
        catch (EmailConfigurationException exception)
        {
            logger.LogWarning(exception, "SMTP chưa được cấu hình để xác nhận email mới.");
            ModelState.AddModelError(string.Empty, "Dịch vụ email chưa được cấu hình. Vui lòng liên hệ quản trị viên.");
            return View(model);
        }
        catch (EmailDeliveryException exception)
        {
            logger.LogError(exception, "Không gửi được email xác nhận địa chỉ mới.");
            ModelState.AddModelError(string.Empty, "Không gửi được email xác nhận. Vui lòng thử lại sau.");
            return View(model);
        }

        TempData["AccountMessage"] = "Hãy kiểm tra hộp thư mới và xác nhận địa chỉ email.";
        return RedirectToAction(nameof(ChangeEmail));
    }

    [AllowAnonymous]
    [HttpGet]
    public async Task<IActionResult> ConfirmNewEmail(string? userId, string? email, string? token)
    {
        if (string.IsNullOrWhiteSpace(userId) ||
            string.IsNullOrWhiteSpace(email) ||
            string.IsNullOrWhiteSpace(token))
        {
            return View("ConfirmEmailChange", false);
        }

        var user = await userManager.FindByIdAsync(userId);
        if (user is null)
        {
            return View("ConfirmEmailChange", false);
        }

        var result = await userManager.ChangeEmailAsync(user, email, token);
        if (result.Succeeded && User.Identity?.IsAuthenticated == true &&
            userManager.GetUserId(User) == user.Id)
        {
            await signInManager.RefreshSignInAsync(user);
        }

        return View("ConfirmEmailChange", result.Succeeded);
    }

    [AllowAnonymous]
    [HttpGet]
    public IActionResult AccessDenied() => View();

    private async Task SendEmailConfirmationAsync(IdentityUser user)
    {
        var token = await userManager.GenerateEmailConfirmationTokenAsync(user);
        var callbackUrl = Url.ActionLink(
            nameof(ConfirmEmail),
            values: new { userId = user.Id, token });
        if (callbackUrl is null)
        {
            throw new EmailConfigurationException("Không thể tạo liên kết xác thực email.");
        }

        await SendLinkAsync(
            user.Email!,
            "Xác thực tài khoản",
            callbackUrl,
            "Xác thực tài khoản",
            HttpContext.RequestAborted);
    }

    private Task SendLinkAsync(
        string recipient,
        string subject,
        string callbackUrl,
        string linkText,
        CancellationToken cancellationToken)
    {
        var safeUrl = HtmlEncoder.Default.Encode(callbackUrl);
        var html = $"<p>Vui lòng nhấn liên kết sau để tiếp tục:</p>" +
                   $"<p><a href=\"{safeUrl}\">{HtmlEncoder.Default.Encode(linkText)}</a></p>";
        var text = $"{linkText}: {callbackUrl}";
        return emailSender.SendEmailAsync(recipient, subject, html, text, cancellationToken);
    }

    private void AddIdentityErrors(IdentityResult result)
    {
        foreach (var error in result.Errors)
        {
            ModelState.AddModelError(string.Empty, error.Description);
        }
    }

    private string GetSafeReturnUrl(string? returnUrl)
    {
        return !string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl)
            ? returnUrl
            : "/";
    }
}
