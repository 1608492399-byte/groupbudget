using GroupBudget.Data;
using GroupBudget.Models;
using GroupBudget.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace GroupBudget.Controllers;

/// <summary>
/// 微信扫码登录：凭证未配置时自动回退邮箱密码；已配置的账号需先绑定 OpenId。
/// </summary>
[AllowAnonymous]
public sealed class WeChatController : Controller
{
    private const string StateCookie = "gb_wx_state";
    private const string PendingCookie = "gb_wx_pending";

    private readonly WeChatAuthService _wechat;
    private readonly ApplicationDbContext _db;
    private readonly SignInManager<IdentityUser> _signIn;
    private readonly UserManager<IdentityUser> _users;
    private readonly IConfiguration _config;

    public WeChatController(ApplicationDbContext db, WeChatAuthService wechat,
        SignInManager<IdentityUser> signIn, UserManager<IdentityUser> users,
        IConfiguration config)
    {
        _db = db;
        _wechat = wechat;
        _signIn = signIn;
        _users = users;
        _config = config;
    }

    private string CallbackUrl =>
        _config["WeChat:CallbackUrl"] ?? Url.Action(nameof(Callback), "WeChat", null, Request.Scheme) ?? string.Empty;

    /// <summary>Identity 登录是 Razor Page，直接用路径跳转，避免生成错误的 /Account/Login。</summary>
    private IActionResult ToLogin(string? error = null, string? returnUrl = null)
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(error)) parts.Add("error=" + Uri.EscapeDataString(error));
        if (!string.IsNullOrWhiteSpace(returnUrl)) parts.Add("returnUrl=" + Uri.EscapeDataString(returnUrl));
        return Redirect("/Identity/Account/Login" + (parts.Count > 0 ? "?" + string.Join("&", parts) : ""));
    }

    public IActionResult Login(string? returnUrl = null)
    {
        if (!_wechat.IsConfigured)
            return ToLogin("微信登录尚未配置，请使用账号密码登录", returnUrl);

        var state = Guid.NewGuid().ToString("N");
        Append(StateCookie, state, 10);
        if (!string.IsNullOrEmpty(returnUrl)) Append("gb_wx_return", returnUrl, 10);
        return Redirect(_wechat.BuildAuthorizeUrl(CallbackUrl, state));
    }

    public async Task<IActionResult> Callback(string? code, string? state)
    {
        var expected = Request.Cookies[StateCookie];
        Response.Cookies.Delete(StateCookie);
        if (string.IsNullOrEmpty(code) || string.IsNullOrEmpty(expected) || state != expected)
            return ToLogin("微信登录校验失败，请重试");

        var openId = await _wechat.ExchangeCodeAsync(code, CallbackUrl);
        if (openId == null)
            return ToLogin("微信授权失败，请重试");

        var binding = await _db.WeChatBindings.AsNoTracking().FirstOrDefaultAsync(x => x.OpenId == openId);
        if (binding == null)
        {
            Append(PendingCookie, openId, 10);
            return ToLogin("首次微信登录，请先用账号密码登录并完成绑定", "/WeChat/Bind");
        }

        var user = await _users.FindByIdAsync(binding.UserId);
        if (user == null)
            return ToLogin("绑定账号已不存在，请联系管理员");

        await _signIn.SignInAsync(user, isPersistent: false);
        var returnUrl = Request.Cookies["gb_wx_return"];
        Response.Cookies.Delete("gb_wx_return");
        return string.IsNullOrEmpty(returnUrl) ? RedirectToAction("Index", "Home") : LocalRedirect(returnUrl);
    }

    [Authorize]
    public IActionResult Bind()
    {
        var openId = Request.Cookies[PendingCookie];
        if (string.IsNullOrEmpty(openId))
            return RedirectToAction("Index", "Home");
        return View(model: openId);
    }

    [HttpPost]
    [Authorize]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> BindConfirm(string openId)
    {
        var pending = Request.Cookies[PendingCookie];
        if (string.IsNullOrEmpty(openId) || pending != openId)
            return RedirectToAction("Index", "Home");

        var userId = _users.GetUserId(User) ?? string.Empty;
        var exists = await _db.WeChatBindings.FirstOrDefaultAsync(x => x.UserId == userId);
        if (exists == null)
        {
            _db.WeChatBindings.Add(new WeChatBinding
            {
                OpenId = openId,
                UserId = userId,
                BoundBy = User.Identity?.Name
            });
        }
        else
        {
            exists.OpenId = openId;
            exists.BoundAt = DateTime.Now;
            exists.BoundBy = User.Identity?.Name;
        }
        await _db.SaveChangesAsync();
        Response.Cookies.Delete(PendingCookie);
        return RedirectToAction("Index", "Home");
    }

    private void Append(string name, string value, int minutes)
    {
        Response.Cookies.Append(name, value, new CookieOptions
        {
            HttpOnly = true,
            Secure = Request.IsHttps,
            SameSite = SameSiteMode.Lax,
            MaxAge = TimeSpan.FromMinutes(minutes)
        });
    }
}
