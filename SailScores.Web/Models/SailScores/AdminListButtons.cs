namespace SailScores.Web.Models.SailScores;

/// <summary>
/// The "New ..." button at the top of an admin list. Rendered by _CreateButton.
/// </summary>
public record AdminCreateButton(string Controller, string Label, string Action = "Create");

/// <summary>
/// The delete and edit buttons at the start of an admin list row. Rendered by _RowActions.
/// </summary>
public record AdminRowActions(string Controller, Guid Id, string ItemName)
{
    public bool CanDelete { get; init; } = true;
    public string CannotDeleteReason { get; init; }
    public bool CanEdit { get; init; } = true;
}
