namespace SailScores.Web.Services.ShareStories;

// Looks for one kind of story in a series' results, such as a tie for first or a clean sweep.
//
// To add one: write a class implementing this, and register it in
// DependencyInjectionExtensions next to the others. When two stories are equally strong, the
// one registered first wins.
//
// Stories must stay true after racing ends, since sites keep the text they first read: tie
// them to a race count ("after 6 races"), never to now ("leads", "this weekend").
public interface IShareStoryCheck
{
    // Null when there's no story here.
    ShareStory Check(ShareStoryContext context);
}

// Strength runs from 0 to 100; the strongest story is the one shared. Text is a sentence
// without its final period, so it can be followed by more.
public record ShareStory(string CheckName, int Strength, string Text);
