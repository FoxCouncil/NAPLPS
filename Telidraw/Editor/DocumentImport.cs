// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

namespace Telidraw.Editor;

/// <summary>
/// Turns imported Telidraw source (what the SVG and bitmap importers write) into commands
/// that can go into a document that already has content.
///
/// The importers write for an empty document: a color, then lines or filled rectangles.
/// They rely on what an empty document has: a hairline pen and a solid fill. In a document
/// with content the stream may have a thick pen or a fill pattern selected at the place the
/// import goes to. So the fragment sets the hairline and the solid fill itself where they
/// are not in force, and puts the stream's own back behind it.
/// </summary>
public static class DocumentImport
{
    /// <summary>
    /// Compile <paramref name="telidraw"/> for the place in a stream whose decoder state is
    /// <paramref name="at"/>: coded with the operand widths in force there.
    /// </summary>
    /// <exception cref="InvalidOperationException">The source does not compile.</exception>
    public static List<(byte opcode, NaplpsOperands operands)> Fragment(string telidraw, NaplpsState at)
    {
        var tokens = new NAPLPS.Telidraw.Lexer(telidraw).Tokenize();
        var parser = new NAPLPS.Telidraw.Parser(tokens);
        var ast = parser.Parse();

        if (parser.Diagnostics.Count > 0)
        {
            throw new InvalidOperationException(parser.Diagnostics[0].ToString());
        }

        // A bare fragment: no CAN and NSR in front (NSR in the middle of a stream would reset
        // it), and the state of the place it goes to, so coordinates get the right width.
        var compiler = new NAPLPS.Telidraw.Compiler(ast)
        {
            BareFormat = true,
            InitialState = at.Clone(),
            InitialPenPosition = at.Pen,
        };

        var fragment = compiler.Compile();

        if (compiler.Diagnostics.Any(diagnostic => diagnostic.Severity == NAPLPS.Telidraw.DiagnosticSeverity.Error))
        {
            throw new InvalidOperationException(compiler.Diagnostics.First(diagnostic => diagnostic.Severity == NAPLPS.Telidraw.DiagnosticSeverity.Error).ToString());
        }

        var content = fragment.Commands.Where(sequence => !sequence.IsSynthetic).Select(sequence => (sequence.Command.OpCode, new NaplpsOperands(sequence.Command.Operands))).ToList();

        if (content.Count == 0)
        {
            return content;
        }

        var defaults = new NaplpsState();
        int width = Math.Max(1, (int)at.MultiByteValue);
        var commands = new List<(byte opcode, NaplpsOperands operands)>(content.Count + 4);
        bool pen = at.LogicalPel != defaults.LogicalPel;
        bool texture = !at.Texture.Equals(defaults.Texture);

        if (pen)
        {
            commands.Add(NaplpsCommandBuilder.BuildDomain(at.SingleByteValue, at.MultiByteValue, at.Dimensionality, new Vector3(defaults.LogicalPel.X, defaults.LogicalPel.Y, 0)));
        }

        if (texture)
        {
            commands.Add(NaplpsCommandBuilder.BuildTexture((byte)defaults.Texture.LineTexture, defaults.Texture.ShouldHighlight, (byte)defaults.Texture.TexturePattern, defaults.Texture.MaskSize, width));
        }

        commands.AddRange(content);

        if (texture)
        {
            commands.Add(NaplpsCommandBuilder.BuildTexture((byte)at.Texture.LineTexture, at.Texture.ShouldHighlight, (byte)at.Texture.TexturePattern, at.Texture.MaskSize, width));
        }

        if (pen)
        {
            commands.Add(NaplpsCommandBuilder.BuildDomain(at.SingleByteValue, at.MultiByteValue, at.Dimensionality, new Vector3(at.LogicalPel.X, at.LogicalPel.Y, 0)));
        }

        return commands;
    }
}
