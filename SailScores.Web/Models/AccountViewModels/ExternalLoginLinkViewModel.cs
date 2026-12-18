using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace SailScores.Web.Models.AccountViewModels
{
    /// <summary>
    /// The page shown after an external sign-in that isn't linked to a SailScores account yet:
    /// log in with a SailScores password to link it, or go on to create a new account.
    /// </summary>
    public class ExternalLoginLinkViewModel
    {
        [Required]
        [EmailAddress]
        [Display(Name = "Username (usually your email address)")]
        public string Email { get; set; }

        [Required]
        [DataType(DataType.Password)]
        public string Password { get; set; }

        // Display only; rebuilt from the external sign-in on every request, never posted.

        [BindNever]
        public string ProviderDisplayName { get; set; }

        /// <summary>
        /// A new account can be created from this sign-in. Off, a newcomer registers with a password.
        /// </summary>
        [BindNever]
        public bool CanRegisterWithProvider { get; set; }

        /// <summary>A SailScores account already uses the provider's email address.</summary>
        [BindNever]
        public bool AccountExists { get; set; }

        /// <summary>
        /// When the matching account has no password: the providers it signs in with.
        /// It can't be linked here, so the page says to sign in with one of these instead.
        /// </summary>
        [BindNever]
        public IList<string> ExistingAccountProviders { get; set; } = new List<string>();
    }
}
