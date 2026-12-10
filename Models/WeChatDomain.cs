using System.ComponentModel.DataAnnotations;

namespace GroupBudget.Models;

/// <summary>微信开放平台扫码登录绑定：OpenId 与系统账号一一对应。</summary>
public class WeChatBinding
{
    public int Id { get; set; }

    [Required, MaxLength(128)]
    public string OpenId { get; set; } = string.Empty;

    [Required]
    public string UserId { get; set; } = string.Empty;

    public DateTime BoundAt { get; set; } = DateTime.Now;

    [MaxLength(100)]
    public string? BoundBy { get; set; }
}
