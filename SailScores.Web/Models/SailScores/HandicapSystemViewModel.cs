using SailScores.Core.Model;
using System.ComponentModel.DataAnnotations;

namespace SailScores.Web.Models.SailScores;

public class HandicapSystemViewModel
{
    public Guid Id { get; set; }
    public Guid? ClubId { get; set; }

    [Required]
    [StringLength(100)]
    public string Name { get; set; }

    [Display(Name = "System Type")]
    public HandicapSystemType SystemType { get; set; }

    [StringLength(2000)]
    public string Description { get; set; }

    // PHRF Time-on-Time only: corrected = elapsed × A / (B + rating). Blank means 600.
    [Display(Name = "A factor")]
    [Range(100, 2000)]
    public decimal? PhrfTotA { get; set; }

    [Display(Name = "B factor")]
    [Range(300, 1000)]
    public decimal? PhrfTotB { get; set; }
}
