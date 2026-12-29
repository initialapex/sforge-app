using Sforge.App.Services;

namespace Sforge.App.ViewModels;

/// <summary>
/// Opens what a sent message names (open-sent-attachment): a picture in its default program, anything else only as the
/// selected entry of a File Explorer window, so a click never runs a file.
/// </summary>
public sealed class SentFiles(IFileOpener pictures, IFileLocator locator)
{
    public void Open(string path)
    {
        if (SentMessage.IsPicture(path))
        {
            pictures.Open(path);
        }
        else
        {
            locator.Show(path);
        }
    }

    /// <summary>A marked file is only shown, a picture too.</summary>
    public void Show(string path) => locator.Show(path);
}
