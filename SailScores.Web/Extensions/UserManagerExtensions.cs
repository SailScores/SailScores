using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using SailScores.Identity.Entities;

namespace SailScores.Web.Extensions;

public static class UserManagerExtensions
{
    /// <summary>
    /// The signed-in user's name as shown on pages ("Updated by"), or null if unknown.
    /// Also looks the user up by <paramref name="email"/>: in a JWT the first user id claim is
    /// the email address, which GetUserAsync doesn't find.
    /// </summary>
    public static async Task<string?> GetDisplayNameAsync(
        this UserManager<ApplicationUser> userManager,
        ClaimsPrincipal principal,
        string? email)
    {
        var user = await userManager.GetUserAsync(principal);
        if (user == null && !string.IsNullOrWhiteSpace(email))
        {
            user = await userManager.FindByEmailAsync(email);
        }
        return user?.GetDisplayName();
    }
}
