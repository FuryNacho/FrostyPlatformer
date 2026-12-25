#nullable enable
using FrostyPlatformer.Global;
using FrostyPlatformer.Rendering;

namespace FrostyPlatformer.States
{
    /// <summary>Ritsteg som flera av editorns delar har gemensamt.</summary>
    internal static class EditorDrawing
    {
        /// <summary>Ritar en en punkt bred ram innanför rektangelns kant.</summary>
        public static void DrawFrame(this IRenderContext rc, int x, int y, int width, int height, RenderColor color)
        {
            int right = x + width - 1, bottom = y + height - 1;
            rc.DrawLine(x,     y,      right, y,      color);
            rc.DrawLine(x,     bottom, right, bottom, color);
            rc.DrawLine(x,     y,      x,     bottom, color);
            rc.DrawLine(right, y,      right, bottom, color);
        }

        /// <summary>Tonar ned det som redan är ritat, så att listan eller dialogen ovanpå går att läsa.</summary>
        public static void DimScreen(this IRenderContext rc, int screenWidth, int screenHeight)
            => rc.FillRect(0, 0, screenWidth, screenHeight, new RenderColor(0, 0, 0, 180));

        public static void DrawCentered(this IRenderContext rc, string text, int screenWidth, int y)
            => rc.DrawText(text, screenWidth / 2 - text.Length * GameConstants.FontCharWidth / 2, y);

        /// <summary>Kapar texten så att den ryms på bredden.</summary>
        public static string FitText(string text, int width)
        {
            int maxChars = width / GameConstants.FontCharWidth;
            return text.Length > maxChars ? text[..maxChars] : text;
        }
    }
}
