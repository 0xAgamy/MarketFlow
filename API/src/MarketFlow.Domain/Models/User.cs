using Microsoft.AspNetCore.Identity;

namespace MarketFlow.Domain.Models;

public class User : IdentityUser
{
    public string DisplayName { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
