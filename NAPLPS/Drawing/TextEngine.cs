// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

namespace NAPLPS.Drawing;

/// <summary>
/// A text engine: the part of a decoder that turns a character into pixels.
///
/// ANSI X3.110 defines the character sets, the character field and the spacing, but no font
/// ("font is not defined", Appendix D). The patterns of the characters "are permanently stored in
/// the receiving device" (5.6). Each decoder thus had its own text, and the library can hold more
/// than one engine. A <see cref="DrawContext"/> draws all its text with one engine
/// (<see cref="DrawContext.TextEngine"/>).
///
/// The decoder places each character before the engine draws it: the engine gets the character
/// and the pen it starts from, and draws in the state of that command.
///
/// To add an engine: make a class from this one, give it a name, draw the character in
/// <see cref="Draw"/>, and add it to <see cref="BuiltIn"/>.
/// </summary>
public abstract class TextEngine
{
    /// <summary>
    /// The strokes of the Microstar MVDI decoder, the decoder of the Prodigy client for DOS,
    /// ported from the decoder itself (see <see cref="MvdiText"/>). Whole pixels, no smoothing.
    /// This is the engine of every system unless another one is set.
    /// </summary>
    public static TextEngine Mvdi { get; } = new MvdiEngine();

    /// <summary>
    /// The TrueType face of the Prodigy client for Windows of 1993, stretched to the character
    /// field. Smooth at any size, and slow: each character goes through a font rasterizer.
    /// </summary>
    public static TextEngine TrueType { get; } = new TrueTypeEngine();

    /// <summary>An 8 by 16 bitmap font of the VGA kind, scaled to the character field.</summary>
    public static TextEngine Bitmap { get; } = new BitmapEngine();

    /// <summary>
    /// The text of the Norpak CRDG MK3, a Telidon decoder board: the two pattern sets of its ROM on
    /// its 256 by 200 pixel grid, by the rules of its program (see <see cref="NorpakText"/>). Each
    /// pixel of the decoder is a block on a larger canvas.
    /// </summary>
    public static TextEngine Norpak { get; } = new NorpakEngine();

    /// <summary>The engine a <see cref="DrawContext"/> starts with.</summary>
    public static TextEngine Default => Mvdi;

    /// <summary>The engines the library holds.</summary>
    public static IReadOnlyList<TextEngine> BuiltIn { get; } = [Mvdi, TrueType, Bitmap, Norpak];

    /// <summary>The engine of that name, or null. The case of the letters does not matter.</summary>
    public static TextEngine? Find(string name)
    {
        foreach (var engine in BuiltIn)
        {
            if (string.Equals(engine.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return engine;
            }
        }

        return null;
    }

    /// <summary>The name of the engine: short, without spaces, for an option or a setting.</summary>
    public abstract string Name { get; }

    /// <summary>
    /// Draws one character. <paramref name="character"/> gives the command
    /// (<see cref="DrawableAsciiChar.Command"/>) and the pen the character starts from
    /// (<see cref="DrawableAsciiChar.Pen"/>); <paramref name="state"/> is the state of that
    /// command (character size, rotation, spacing, colours).
    /// </summary>
    public abstract void Draw(DrawableAsciiChar character, Image<Rgba32> image, NaplpsState state, Size size);

    public override string ToString()
    {
        return Name;
    }

    private sealed class MvdiEngine : TextEngine
    {
        public override string Name => "mvdi";

        public override void Draw(DrawableAsciiChar character, Image<Rgba32> image, NaplpsState state, Size size)
        {
            // ANSI X3.110 5.3.2.1: a non-spacing accent leaves no advance and is composed onto the
            // FOLLOWING spacing char; it draws nothing on its own (the base glyph overlays it via
            // OverlayAccentCode). See DrawMvdiFont.
            if (character.Command.IsNonSpacing)
            {
                return;
            }

            character.DrawMvdiFont(image, state, size, character.Command.AsciiCharacter);
        }
    }

    private sealed class TrueTypeEngine : TextEngine
    {
        public override string Name => "truetype";

        public override void Draw(DrawableAsciiChar character, Image<Rgba32> image, NaplpsState state, Size size)
        {
            // The old switch for the bitmap font still turns this engine into the bitmap one.
            if (Drawable.Options.UseBitmapFont)
            {
                character.DrawBitmapFont(image, state, size, character.Command.AsciiCharacter);
                return;
            }

            character.DrawTrueTypeFont(image, state, size, character.Command.AsciiCharacter);
        }
    }

    private sealed class BitmapEngine : TextEngine
    {
        public override string Name => "bitmap";

        public override void Draw(DrawableAsciiChar character, Image<Rgba32> image, NaplpsState state, Size size)
        {
            character.DrawBitmapFont(image, state, size, character.Command.AsciiCharacter);
        }
    }

    private sealed class NorpakEngine : TextEngine
    {
        public override string Name => "norpak";

        public override void Draw(DrawableAsciiChar character, Image<Rgba32> image, NaplpsState state, Size size)
        {
            // A non-spacing accent draws nothing by itself: the decoder holds it and draws it on
            // the cursor of the next character (NorpakText, rule 7).
            if (character.Command.IsNonSpacing)
            {
                return;
            }

            NorpakText.Draw(character, image, state, size);
        }
    }
}
