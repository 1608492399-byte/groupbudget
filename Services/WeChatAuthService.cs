using System.Net.Http.Json;
using System.Text.Json.Serialization;

namespace GroupBudget.Services;

/// <summary>
/// 微信开放平台网站应用扫码登录。未配置 AppId/AppSecret 时 IsConfigured=false，
/// 登录页自动降级为邮箱密码，不影响现有账号使用。
/// </summary>
public sealed class WeChatAuthService
{
    private readonly IConfiguration _config;
    private readonly HttpClient _http;

    public WeChatAuthService(IConfiguration config, IHttpClientFactory httpFactory)
    {
        _config = config;
        _http = httpFactory.CreateClient();
    }

    public string AppId => _config["WeChat:AppId"] ?? string.Empty;
    public string AppSecret => _config["WeChat:AppSecret"] ?? string.Empty;

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(AppId) && !string.IsNullOrWhiteSpace(AppSecret);

    /// <summary>生成扫码授权跳转地址；redirectUri 必须是微信后台登记的完整回调地址。</summary>
    public string BuildAuthorizeUrl(string redirectUri, string state)
    {
        var url = "https://open.weixin.qq.com/connect/qrconnect?" +
                  "appid=" + Uri.EscapeDataString(AppId) +
                  "&redirect_uri=" + Uri.EscapeDataString(redirectUri) +
                  "&response_type=code&scope=snsapi_login&state=" + Uri.EscapeDataString(state) +
                  "#wechat_redirect";
        return url;
    }

    /// <summary>用 code 换取 openid；失败返回 null。</summary>
    public async Task<string?> ExchangeCodeAsync(string code, string redirectUri)
    {
        if (!IsConfigured) return null;
        var url = "https://api.weixin.qq.com/sns/oauth2/access_token?" +
                  "appid=" + Uri.EscapeDataString(AppId) +
                  "&secret=" + Uri.EscapeDataString(AppSecret) +
                  "&code=" + Uri.EscapeDataString(code) +
                  "&grant_type=authorization_code&redirect_uri=" + Uri.EscapeDataString(redirectUri);
        try
        {
            var result = await _http.GetFromJsonAsync<TokenResponse>(url);
            return string.IsNullOrWhiteSpace(result?.OpenId) ? null : result.OpenId;
        }
        catch
        {
            return null;
        }
    }

    private sealed class TokenResponse
    {
        [JsonPropertyName("openid")]
        public string? OpenId { get; set; }

        [JsonPropertyName("errcode")]
        public int ErrorCode { get; set; }
    }
}
