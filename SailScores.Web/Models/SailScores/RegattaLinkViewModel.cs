namespace SailScores.Web.Models.SailScores;

// A link up to a regatta's page, shown with a back arrow. (The outline flag is the regatta
// page's own QR code button.)
public record RegattaLinkViewModel(string Name, string Path);
