using SailScores.Web.Models.SailScores;

namespace SailScores.Web.Services.Interfaces;

public interface ISeriesShareImageRenderer
{
    // Draws the image as a PNG. A logo that can't be read is left off.
    byte[] Render(SeriesShareImageModel model, byte[] logo);
}
