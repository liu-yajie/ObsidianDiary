using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace ObsidianDiary.App;

internal static class ApplicationIconFactory
{
    public static WindowIcon Create()
    {
        var bitmap = new RenderTargetBitmap(new PixelSize(32, 32), new Vector(96, 96));
        using (var context = bitmap.CreateDrawingContext())
        {
            context.FillRectangle(
                new SolidColorBrush(Color.Parse("#171717")),
                new Rect(0, 0, 32, 32),
                7);
            context.FillRectangle(
                new SolidColorBrush(Color.Parse("#FFFFFF")),
                new Rect(8, 9, 16, 2),
                1);
            context.FillRectangle(
                new SolidColorBrush(Color.Parse("#FFFFFF")),
                new Rect(8, 15, 12, 2),
                1);
            context.FillRectangle(
                new SolidColorBrush(Color.Parse("#FFFFFF")),
                new Rect(8, 21, 16, 2),
                1);
        }
        return new WindowIcon(bitmap);
    }
}
