namespace SailScores.Web.Models.SailScores;

public class AdminToDoViewModel
{
    public String Title { get; set; }
    public String Details { get; set; }
    public bool Completed { get; set; }
    public ToDoLinkViewModel Link { get; set; }

    // Set when a predecessor step isn't done yet; the tip is shown grayed out
    // without a link, with this text explaining what to do first.
    public String BlockedReason { get; set; }
    public bool IsBlocked => !Completed && !String.IsNullOrEmpty(BlockedReason);

}