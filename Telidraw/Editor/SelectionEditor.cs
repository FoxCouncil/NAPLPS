// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

namespace Telidraw.Editor;

/// <summary>An edit to a selection, ready to run through the undo manager, and where the
/// selected commands sit in the stream once it has run.</summary>
public sealed record SelectionEdit(IEditorAction Action, IReadOnlyList<int> Selection);

/// <summary>
/// Moves or deletes selected commands without disturbing anything else in the picture.
///
/// A NAPLPS stream is not a list of independent objects. A command draws from wherever the
/// commands before it left the drawing point, in whatever color and texture they left
/// selected, so shifting or removing one command can silently shift or repaint the ones
/// after it. This class does not model those dependencies command by command. It edits a
/// scratch copy, has the library decode it again, and compares every drawn command with
/// where it should be: the selected ones displaced, all the others exactly where they were.
/// Wherever the decoder disagrees, it sets the drawing point explicitly (re-using a POINT SET
/// that is already there, or adding one) and decodes again, until the picture is right. If
/// it cannot get there, it returns null and nothing is changed.
/// </summary>
public static class SelectionEditor
{
    /// <summary>True for a command that puts something on the screen (as opposed to one that
    /// only moves the drawing point or sets an attribute).</summary>
    public static bool IsDrawn(NaplpsCommand command) => command switch
    {
        PointCommand point => point.IsVisible,
        LineCommand or RectangleCommand or RectangleSetCommand or PolygonCommand or ArcCommand => true,
        IncrementalLineCommand or IncrementalPolygonFilledCommand or IncrementalPointCommand => true,
        AsciiCharCommand or MosaicElementCommand => true,
        _ => false
    };

    /// <summary>
    /// The points that fix where a drawn command sits. Two decodes of the same command drew
    /// it in the same place exactly when these are equal. The first point is where it starts.
    /// </summary>
    public static Vector3[] Shape(NaplpsSequence sequence)
    {
        switch (sequence.Command)
        {
            case ArcCommand { IsValid: true } arc:
            {
                // Not Points: for the SET forms it also holds a raw displacement.
                return [arc.StartPoint, arc.IntermediatePointDisplacement, arc.EndPointDisplacement];
            }

            case RectangleCommand rectangle when rectangle.Points.Count > 0:
            {
                return [rectangle.Points[0], rectangle.Points[0] + rectangle.Dimensions];
            }

            case RectangleSetCommand rectangleSet:
            {
                return [rectangleSet.StartPoint, rectangleSet.StartPoint + rectangleSet.Dimensions];
            }

            case GeometricDrawingCommandBase { Points.Count: > 0 } geometry:
            {
                return [.. geometry.Points];
            }

            case AsciiCharCommand character:
            {
                // Where the glyph is really drawn, after any automatic wrap.
                return [character.DrawPen];
            }

            case IncrementalPointCommand { Deposits.Count: > 0 } raster:
            {
                // Where the pels land: the raster starts at the drawing point FIELD left, and
                // wraps in the active field. The first and the last deposit fix both.
                var first = raster.Deposits[0];
                var last = raster.Deposits[^1];
                return [new Vector3(first.X, first.Y, 0), new Vector3(last.X, last.Y, 0)];
            }

            default:
            {
                // Mosaics are placed at the drawing point.
                return [sequence.State.Pen];
            }
        }
    }

    /// <summary>
    /// The attributes a drawn command is painted with, as decoded at its place in the stream.
    /// Two decodes painted it the same way exactly when these are equal. Only the attributes
    /// that reach this kind of command count: the fill pattern does nothing to a line, and
    /// the line texture nothing to a letter.
    /// </summary>
    private static string Look(NaplpsSequence sequence)
    {
        var state = sequence.State;
        var texture = state.Texture;

        var look = new List<object> { state.ColorMode, state.IsTransparent };

        if (state.ColorMode == 0)
        {
            // Direct color: the color values themselves. The palette addresses are not read.
            look.AddRange([state.Foreground, state.Background]);
        }
        else
        {
            // A palette index is only a color through the palette in force at this point of
            // the stream: a SET COLOR that moved changes what the same index paints.
            look.AddRange([state.ColorMapForeground, state.ColorMapBackground]);
            look.Add(state.ColorMap.TryGetValue(state.ColorMapForeground, out var foreground) ? foreground : default);
            look.Add(state.ColorMap.TryGetValue(state.ColorMapBackground, out var background) ? background : default);
        }

        switch (sequence.Command)
        {
            case AsciiCharCommand or MosaicElementCommand:
            {
                look.AddRange([state.CharSize, state.TextRotation, state.TextPath, state.TextSpacing, state.TextInterrowSpacing, state.TextSizeMode, state.LogicalPel]);
            }
            break;

            case IncrementalPointCommand raster:
            {
                // The size of the field and of the raster. Where they are is in Shape.
                look.AddRange([state.LogicalPel, state.Field.IsSet, state.Field.Dimensions, raster.Deposits.Count, raster.ScrollBreaks.Count]);
            }
            break;

            case FillableGeometricDrawingCommandBase { ShouldFill: true } or IncrementalPolygonFilledCommand:
            {
                look.AddRange([state.LogicalPel, texture.TexturePattern, texture.MaskSize, texture.ShouldHighlight]);
            }
            break;

            default:
            {
                look.AddRange([state.LogicalPel, texture.LineTexture]);
            }
            break;
        }

        return string.Join('|', look);
    }

    /// <summary>Smallest coordinate step an operand of this many bytes carries.</summary>
    private static float Resolution(int multiByteValue) => 1f / (1 << (Math.Clamp(multiByteValue, 1, 8) * 3 - 1));

    /// <summary>
    /// Plan a move of the selected commands by (dx, dy), in unit-screen coordinates. Returns
    /// null when there is nothing to move or the move cannot be made without changing the
    /// rest of the picture.
    /// </summary>
    public static SelectionEdit? PlanMove(NaplpsFormat format, IEnumerable<int> selection, float dx, float dy)
    {
        var selected = selection.Where(i => i >= 0 && i < format.Commands.Count).ToHashSet();

        if (selected.Count == 0 || !CanEdit(format))
        {
            return null;
        }

        var drawn = selected.Where(i => IsDrawn(format.Commands[i].Command)).ToHashSet();

        // Nothing drawn in the selection: a POINT SET picked on its own (from the command
        // list, say). Move the drawing point; whatever is drawn from it follows.
        if (drawn.Count == 0)
        {
            return PlanMoveOfDrawingPoints(format, selected, dx, dy);
        }

        // One displacement for the whole selection, coded exactly at every width involved.
        float coarsest = drawn.Max(i => Resolution(format.Commands[i].State.MultiByteValue));
        dx = MathF.Round(dx / coarsest) * coarsest;
        dy = MathF.Round(dy / coarsest) * coarsest;

        if (dx == 0 && dy == 0)
        {
            return null;
        }

        var delta = new Vector3(dx, dy, 0);
        var plan = new Plan(format);

        foreach (int index in drawn)
        {
            plan.Want(index, [.. Shape(format.Commands[index]).Select(point => point + delta)]);
        }

        // Coordinates a command carries as absolute values are shifted in place.
        foreach (int index in drawn.OrderBy(i => i))
        {
            if (format.Commands[index].Command is IncrementalPointCommand)
            {
                ShiftRasterSetUp(plan, format, index, dx, dy);
                continue;
            }

            var shifted = ShiftAbsoluteVertices(format.Commands[index], dx, dy);

            if (shifted != null)
            {
                plan.Replace(index, format.Commands[index].Command.OpCode, shifted);
            }
        }

        return plan.Settle() ? plan.ToEdit(selected) : null;
    }

    /// <summary>
    /// A raster carries no position: it starts where FIELD left the drawing point and wraps in
    /// that field. It is moved by moving the origin of the FIELD that sets it up, and any
    /// POINT SET between the two. Without such a FIELD nothing is shifted, and the plan fails.
    /// </summary>
    private static void ShiftRasterSetUp(Plan plan, NaplpsFormat format, int rasterIndex, float dx, float dy)
    {
        for (int i = rasterIndex - 1; i >= 0 && !IsDrawn(format.Commands[i].Command); i--)
        {
            var sequence = format.Commands[i];
            int width = Math.Max(1, (int)sequence.State.MultiByteValue);

            if (sequence.State.Dimensionality != 2)
            {
                return;
            }

            if (sequence.Command is PointSetAbsoluteCommand)
            {
                plan.Replace(i, sequence.Command.OpCode, Recode(typeof(PointSetAbsoluteCommand), sequence.Command.Operands, width, width, dx, dy));
            }
            else if (sequence.Command is IncrementalFieldCommand)
            {
                // Origin and dimensions. With the dimensions alone the origin is the drawing
                // point, which is not this command's to move.
                if (sequence.Command.Operands.Count == width * 2)
                {
                    var (x, y) = NaplpsEncoder.DecodeVertex2D(sequence.Command.Operands, 0, width);
                    var operands = NaplpsEncoder.EncodeVertex2D(x + dx, y + dy, width);
                    operands.AddRange(sequence.Command.Operands.Skip(width));
                    plan.Replace(i, sequence.Command.OpCode, operands);
                }

                return;
            }
        }
    }

    /// <summary>
    /// The commands that are in the stream only for the raster at <paramref name="index"/>:
    /// the DOMAIN, FIELD, POINT SET and color in front of it, and the bare FIELD and the DOMAIN
    /// that put the active field and the logical pel back behind it.
    /// </summary>
    private static HashSet<int> RasterGroup(NaplpsFormat format, int index)
    {
        var group = new HashSet<int> { index };

        for (int before = index - 1; before >= 0; before--)
        {
            var command = format.Commands[before].Command;

            if (IsDrawn(command) || command is not (PointSetAbsoluteCommand or PointSetRelativeCommand or SelectColorCommand or TextureCommand or IncrementalFieldCommand or DomainCommand))
            {
                break;
            }

            group.Add(before);
        }

        for (int after = index + 1; after < format.Commands.Count; after++)
        {
            var command = format.Commands[after].Command;

            if (command is not (IncrementalFieldCommand { Operands.Count: 0 } or DomainCommand))
            {
                break;
            }

            group.Add(after);
        }

        return group;
    }

    /// <summary>
    /// Plan the removal of the selected commands. The drawing-point and attribute commands
    /// that served only the removed ones go with them, when the rest of the picture stays the
    /// same without them.
    /// </summary>
    public static SelectionEdit? PlanDelete(NaplpsFormat format, IEnumerable<int> selection)
    {
        var selected = selection.Where(i => i >= 0 && i < format.Commands.Count).ToHashSet();

        if (selected.Count == 0 || !CanEdit(format))
        {
            return null;
        }

        // First attempt: the selection plus the commands that only set things up for it.
        var withSetup = new HashSet<int>(selected);

        foreach (int index in selected.Where(i => IsDrawn(format.Commands[i].Command)))
        {
            for (int before = index - 1; before >= 0 && !IsDrawn(format.Commands[before].Command); before--)
            {
                if (format.Commands[before].Command is PointSetAbsoluteCommand or PointSetRelativeCommand or SelectColorCommand or TextureCommand)
                {
                    withSetup.Add(before);
                }
                else
                {
                    break;
                }
            }
        }

        var attempts = new List<HashSet<int>> { withSetup, selected };

        // A raster comes with commands in front of it and behind it that are only there for
        // it. They go too, when what follows in the stream is then decoded as before.
        var rasters = selected.Where(i => format.Commands[i].Command is IncrementalPointCommand).ToList();

        if (rasters.Count > 0)
        {
            var withGroups = new HashSet<int>(withSetup);

            foreach (int index in rasters)
            {
                withGroups.UnionWith(RasterGroup(format, index));
            }

            attempts.Insert(0, withGroups);
        }

        foreach (var removal in attempts)
        {
            var plan = new Plan(format);

            foreach (int index in removal.OrderByDescending(i => i))
            {
                plan.Remove(index);
            }

            if (plan.Settle(checkLook: true) && plan.EndsAsBefore())
            {
                return plan.ToEdit([]);
            }
        }

        return null;
    }

    /// <summary>
    /// The commands that are selected and moved as one with the command at
    /// <paramref name="index"/>: for a character, the unbroken run of characters it belongs to
    /// (a word or line of text); for anything else, the command alone.
    /// </summary>
    public static IReadOnlyList<int> GroupOf(NaplpsFormat format, int index)
    {
        if (index < 0 || index >= format.Commands.Count || format.Commands[index].Command is not AsciiCharCommand)
        {
            return [index];
        }

        int first = index;
        int last = index;

        while (first > 0 && format.Commands[first - 1].Command is AsciiCharCommand)
        {
            first--;
        }

        while (last < format.Commands.Count - 1 && format.Commands[last + 1].Command is AsciiCharCommand)
        {
            last++;
        }

        return [.. Enumerable.Range(first, last - first + 1)];
    }

    /// <summary>A scratch copy can stand in for the format only when every sequence is a
    /// plain coded command: macro expansions and spliced operands do not map one to one.</summary>
    private static bool CanEdit(NaplpsFormat format)
    {
        return !format.IsStreaming && format.Commands.All(sequence => !sequence.IsSynthetic && sequence.RawCodedBytes is null);
    }

    private static SelectionEdit? PlanMoveOfDrawingPoints(NaplpsFormat format, HashSet<int> selected, float dx, float dy)
    {
        var actions = new List<IEditorAction>();

        foreach (int index in selected.OrderBy(i => i))
        {
            if (format.Commands[index].Command is PointSetAbsoluteCommand)
            {
                var shifted = ShiftAbsoluteVertices(format.Commands[index], dx, dy);

                if (shifted != null)
                {
                    actions.Add(new ReplaceCommandAction(format, index, format.Commands[index].Command.OpCode, shifted));
                }
            }
        }

        return actions.Count == 0 ? null : new SelectionEdit(new CompositeAction(actions), [.. selected.OrderBy(i => i)]);
    }

    /// <summary>
    /// The command's operands with (dx, dy) added to every coordinate it carries as an
    /// absolute position, or null when it carries none. Which coordinates those are follows
    /// the decoder: every one for POINT (SET) ABS, LINE ABS and LINE SET ABS; the first of
    /// each pair for LINE SET REL; the first for the SET forms of rectangle, polygon and arc.
    /// </summary>
    private static NaplpsOperands? ShiftAbsoluteVertices(NaplpsSequence sequence, float dx, float dy)
    {
        if (sequence.State.Dimensionality != 2 || AbsoluteVertices(sequence.Command.GetType()) == null)
        {
            return null;
        }

        int width = Math.Max(1, (int)sequence.State.MultiByteValue);

        return Recode(sequence.Command.GetType(), sequence.Command.Operands, width, width, dx, dy);
    }

    /// <summary>Which coordinates of a command of this type are absolute positions; null
    /// when none are (the command is placed by the drawing point alone).</summary>
    private static Func<int, bool>? AbsoluteVertices(Type commandType)
    {
        if (commandType == typeof(PointSetAbsoluteCommand) || commandType == typeof(PointAbsoluteCommand)
            || commandType == typeof(LineAbsoluteCommand) || commandType == typeof(LineSetAbsoluteCommand))
        {
            return _ => true;
        }

        if (commandType == typeof(LineSetRelativeCommand))
        {
            return vertex => vertex % 2 == 0;
        }

        if (typeof(RectangleSetCommand).IsAssignableFrom(commandType)
            || commandType == typeof(PolygonSetFilledCommand) || commandType == typeof(PolygonSetOutlinedCommand)
            || commandType == typeof(ArcSetFilledCommand) || commandType == typeof(ArcSetOutlinedCommand))
        {
            return vertex => vertex == 0;
        }

        return null;
    }

    /// <summary>True for a command whose operands are all coordinates.</summary>
    private static bool IsAllCoordinates(Type commandType)
    {
        return typeof(PointCommand).IsAssignableFrom(commandType) || typeof(LineCommand).IsAssignableFrom(commandType)
            || typeof(RectangleCommand).IsAssignableFrom(commandType) || typeof(RectangleSetCommand).IsAssignableFrom(commandType)
            || typeof(PolygonCommand).IsAssignableFrom(commandType) || typeof(ArcCommand).IsAssignableFrom(commandType);
    }

    /// <summary>
    /// Decode a command's coordinates at one width and code them again at another, adding
    /// (dx, dy) to the absolute ones.
    /// </summary>
    private static NaplpsOperands Recode(Type commandType, NaplpsOperands operands, int fromWidth, int toWidth, float dx, float dy)
    {
        var isAbsolute = AbsoluteVertices(commandType);
        var result = new NaplpsOperands();

        for (int offset = 0, vertex = 0; offset < operands.Count; offset += fromWidth, vertex++)
        {
            var (x, y) = NaplpsEncoder.DecodeVertex2D(operands, offset, fromWidth);

            if (isAbsolute != null && isAbsolute(vertex))
            {
                x += dx;
                y += dy;
            }

            result.AddRange(NaplpsEncoder.EncodeVertex2D(x, y, toWidth));
        }

        return result;
    }

    // ---- Copy and paste -----------------------------------------------------------------

    /// <summary>
    /// Shapes lifted out of a stream so they can be drawn again somewhere else: each with the
    /// place it started from and the attributes it was painted with, because in the stream
    /// those lived in other commands.
    /// </summary>
    public sealed class Clipping
    {
        internal List<Piece> Pieces { get; } = [];

        public int Count => Pieces.Count;
    }

    internal sealed record Piece(
        Type CommandType,
        byte OpCode,
        NaplpsOperands Operands,
        int Width,
        int SourceIndex,
        Vector3[] Shape,
        string Look,
        NaplpsState State);

    /// <summary>Copy the selected drawn commands. Null when none of the selection is drawn.</summary>
    public static Clipping? Copy(NaplpsFormat format, IEnumerable<int> selection)
    {
        var clipping = new Clipping();

        foreach (int index in selection.Where(i => i >= 0 && i < format.Commands.Count).Distinct().OrderBy(i => i))
        {
            var sequence = format.Commands[index];

            if (!IsDrawn(sequence.Command) || sequence.IsSynthetic || sequence.State.Dimensionality != 2)
            {
                continue;
            }

            // A PDI command is kept in its 8-bit form whatever the file codes it as: that
            // form is read the same wherever it is pasted. The paste codes it for the stream.
            byte opcode = sequence.Command.OpCode;
            var operands = new NaplpsOperands(sequence.Command.Operands);

            if (StreamCoding.IsSevenBitPdi(sequence))
            {
                (opcode, operands) = StreamCoding.ToEightBit(opcode, operands);
            }

            clipping.Pieces.Add(new Piece(
                sequence.Command.GetType(),
                opcode,
                operands,
                Math.Max(1, (int)sequence.State.MultiByteValue),
                index,
                Shape(sequence),
                Look(sequence),
                sequence.State));
        }

        return clipping.Count == 0 ? null : clipping;
    }

    /// <summary>
    /// Plan drawing the copied shapes again at the end of the stream, displaced by (dx, dy).
    /// Before each shape the plan sets whatever differs from how it was first drawn: the
    /// drawing point, the color, the texture, the text attributes, the logical pel. The
    /// result is decoded and compared with the original; null if a shape would not come out
    /// the same (a direct color this stream cannot code, say).
    /// </summary>
    public static SelectionEdit? PlanPaste(NaplpsFormat format, Clipping clipping, float dx, float dy)
    {
        if (!CanEdit(format) || clipping.Count == 0)
        {
            return null;
        }

        var scratch = NaplpsFormat.FromBytes(format.ToBytes(), format.SystemType);

        if (scratch.Commands.Count != format.Commands.Count || scratch.State.Dimensionality != 2)
        {
            return null;
        }

        int start = scratch.Commands.Count;
        float resolution = Resolution(scratch.State.MultiByteValue);
        dx = MathF.Round(dx / resolution) * resolution;
        dy = MathF.Round(dy / resolution) * resolution;
        var delta = new Vector3(dx, dy, 0);

        var pasted = new List<(int Index, Piece Piece)>();
        Piece? previous = null;

        foreach (var piece in clipping.Pieces)
        {
            var from = piece.State;
            var now = scratch.State;
            int width = Math.Max(1, (int)now.MultiByteValue);

            // A character that followed straight on from the one before needs no setting up:
            // the text cursor is already where it goes.
            bool continuesRun = previous != null
                && piece.CommandType == typeof(AsciiCharCommand) && previous.CommandType == typeof(AsciiCharCommand)
                && piece.SourceIndex == previous.SourceIndex + 1;

            if (!continuesRun)
            {
                SetUpFor(scratch, from, piece.CommandType, piece.Shape[0] + delta, delta);
            }

            var operands = IsAllCoordinates(piece.CommandType)
                ? Recode(piece.CommandType, piece.Operands, piece.Width, width, dx, dy)
                : RecodeStep(piece, width);

            // A character is only a character while the text set is in GL.
            if (piece.OpCode is >= 0x20 and <= 0x7F && !StreamCoding.LeftIsText(scratch.State))
            {
                scratch.AddCommand(StreamCoding.ShiftIn);
            }

            scratch.AddCommand(piece.OpCode, operands);
            pasted.Add((scratch.Commands.Count - 1, piece));
            previous = piece;
        }

        // What is drawn after the paste finds the active field and the logical pel as they were.
        RestoreFieldAndPel(scratch, format.State);

        // Decode what was built and hold it against the original.
        scratch.Reparse();

        float tolerance = Resolution(Math.Min(scratch.State.MultiByteValue, clipping.Pieces.Min(piece => piece.Width))) * 1.01f;

        foreach (var (index, piece) in pasted)
        {
            if (index >= scratch.Commands.Count || scratch.Commands[index].Command.GetType() != piece.CommandType)
            {
                return null;
            }

            var shape = Shape(scratch.Commands[index]);

            if (shape.Length != piece.Shape.Length
                || !shape.Zip(piece.Shape).All(pair => MathF.Abs(pair.First.X - pair.Second.X - dx) <= tolerance && MathF.Abs(pair.First.Y - pair.Second.Y - dy) <= tolerance)
                || Look(scratch.Commands[index]) != piece.Look)
            {
                return null;
            }
        }

        var coded = InDocumentCoding(format, scratch, [.. Enumerable.Range(0, start), .. Enumerable.Repeat(-1, scratch.Commands.Count - start)]);
        var added = coded.Stream.Commands.Skip(start).Select(sequence => (sequence.Command.OpCode, new NaplpsOperands(sequence.Command.Operands))).ToList();

        return new SelectionEdit(new AddCommandsAction(added), [.. pasted.Select(entry => coded.Index[entry.Index])]);
    }

    /// <summary>
    /// Add to <paramref name="scratch"/> whatever commands make a command of type
    /// <paramref name="commandType"/>, added next, come out as it did under the state
    /// <paramref name="from"/>, starting at <paramref name="start"/>: the logical pel, the
    /// color, the texture, the text attributes and the drawing point, each only if the stream
    /// is not already there.
    /// </summary>
    private static void SetUpFor(NaplpsFormat scratch, NaplpsState from, Type commandType, Vector3 start, Vector3 shift = default)
    {
        var now = scratch.State;
        int width = Math.Max(1, (int)now.MultiByteValue);
        bool isCharacter = commandType == typeof(AsciiCharCommand) || commandType == typeof(MosaicElementCommand);
        bool isRaster = commandType == typeof(IncrementalPointCommand);

        if (now.LogicalPel != from.LogicalPel)
        {
            scratch.AddCommand(NaplpsCommandBuilder.OpDomain, NaplpsCommandBuilder.BuildDomain(now.SingleByteValue, now.MultiByteValue, now.Dimensionality, new Vector3(from.LogicalPel.X, from.LogicalPel.Y, 0)).operands);
        }

        AddColor(scratch, from);

        if (!isCharacter && !isRaster && !now.Texture.Equals(from.Texture))
        {
            var texture = NaplpsCommandBuilder.BuildTexture((byte)from.Texture.LineTexture, from.Texture.ShouldHighlight, (byte)from.Texture.TexturePattern, from.Texture.MaskSize, width);
            scratch.AddCommand(texture.opcode, texture.operands);
        }

        if (isCharacter
            && (now.CharSize != from.CharSize || now.TextRotation != from.TextRotation || now.TextPath != from.TextPath
                || now.TextSpacing != from.TextSpacing || now.TextInterrowSpacing != from.TextInterrowSpacing))
        {
            var text = NaplpsCommandBuilder.BuildText(from.CharSize.X, from.CharSize.Y, from.TextSpacing, from.TextPath, from.TextRotation, from.TextInterrowSpacing, multiByteValue: width);
            scratch.AddCommand(text.opcode, text.operands);
        }

        // The active field. A raster wraps in it and starts where FIELD leaves the drawing
        // point, so its field is set again unless the stream stands exactly there already.
        // Text wraps and scrolls in it. Nothing else is touched by it.
        bool fieldWritten = false;

        if (isRaster && from.Field.IsSet)
        {
            var origin = from.Field.Origin + shift;
            var at = scratch.State.DrawingPoint;

            bool inPlace = SameField(scratch.State.Field, new NaplpsField(origin, from.Field.Dimensions))
                && MathF.Abs(at.X - start.X) <= 1e-6f && MathF.Abs(at.Y - start.Y) <= 1e-6f;

            if (!inPlace)
            {
                var field = NaplpsCommandBuilder.BuildField(origin, from.Field.Dimensions, width);
                scratch.AddCommand(field.opcode, field.operands);
                fieldWritten = true;
            }
        }
        else if (isCharacter)
        {
            var wanted = from.Field.IsSet ? new NaplpsField(from.Field.Origin + shift, from.Field.Dimensions) : from.Field;

            if (!SameField(scratch.State.Field, wanted))
            {
                AddField(scratch, wanted);
            }
        }

        // Everything is drawn from the drawing point except the forms that carry their own
        // start. LINE ABS draws from the drawing point to its coordinates.
        bool ownStart = AbsoluteVertices(commandType) != null && commandType != typeof(LineAbsoluteCommand);
        var pen = scratch.State.Pen;

        // After a FIELD written here for a raster the point is written too, as the Raster
        // Paint tool writes it: a decoder that leaves the drawing point on the field's origin
        // needs it.
        if (!ownStart && (fieldWritten || MathF.Abs(pen.X - start.X) > 1e-6f || MathF.Abs(pen.Y - start.Y) > 1e-6f))
        {
            scratch.AddCommand(NaplpsCommandBuilder.OpPointSetAbsolute, NaplpsEncoder.EncodeVertex2D(start.X, start.Y, width));
        }
    }

    private static bool SameField(NaplpsField a, NaplpsField b)
    {
        return a.IsSet == b.IsSet && (!a.IsSet || (a.Origin == b.Origin && a.Dimensions == b.Dimensions));
    }

    /// <summary>FIELD with the given origin and dimensions; with no operands (the full unit
    /// screen) when <paramref name="field"/> is not set.</summary>
    private static void AddField(NaplpsFormat scratch, NaplpsField field)
    {
        int width = Math.Max(1, (int)scratch.State.MultiByteValue);
        var command = field.IsSet ? NaplpsCommandBuilder.BuildField(field.Origin, field.Dimensions, width) : NaplpsCommandBuilder.BuildField(multiByteValue: width);
        scratch.AddCommand(command.opcode, command.operands);
    }

    /// <summary>
    /// End <paramref name="scratch"/> with the active field and the logical pel of
    /// <paramref name="wanted"/>, so that what is added to the stream later is drawn as it
    /// would have been.
    /// </summary>
    private static void RestoreFieldAndPel(NaplpsFormat scratch, NaplpsState wanted)
    {
        if (!SameField(scratch.State.Field, wanted.Field))
        {
            AddField(scratch, wanted.Field);
        }

        var now = scratch.State;

        if (now.LogicalPel != wanted.LogicalPel)
        {
            var domain = NaplpsCommandBuilder.BuildDomain(now.SingleByteValue, now.MultiByteValue, now.Dimensionality, new Vector3(wanted.LogicalPel.X, wanted.LogicalPel.Y, 0));
            scratch.AddCommand(domain.opcode, domain.operands);
        }
    }

    // ---- Layer order ---------------------------------------------------------------------

    /// <summary>
    /// Plan regrouping the stream so that commands are drawn in the order of
    /// <paramref name="rank"/> (lowest first), keeping the order they have within one rank.
    /// This is what moving a layer means in a format that has none: the layer's shapes are
    /// drawn earlier or later, so they end up behind or in front of the others.
    ///
    /// Each drawn command travels with the commands that set it up (those between it and the
    /// drawn command before it). Where a shape relied on something set earlier that is no
    /// longer before it, that is set again in front of it. The leading commands of the file
    /// (resets, the DOMAIN) and anything after the last drawn command stay where they are.
    /// The result is decoded and every shape compared with how it was; null if any would
    /// change, and <paramref name="alreadyInOrder"/> when there is nothing to do.
    /// </summary>
    public static SelectionEdit? PlanLayerOrder(NaplpsFormat format, Func<NaplpsSequence, int> rank, out bool alreadyInOrder)
    {
        alreadyInOrder = false;

        if (!CanEdit(format))
        {
            return null;
        }

        var commands = format.Commands;
        int lastDrawn = commands.FindLastIndex(sequence => IsDrawn(sequence.Command));

        if (lastDrawn < 0)
        {
            alreadyInOrder = true;
            return null;
        }

        // The file's own preamble: everything before the first command that draws or sets
        // up a shape.
        int preambleEnd = commands.FindIndex(sequence => IsDrawn(sequence.Command)
            || sequence.Command is PointSetAbsoluteCommand or PointSetRelativeCommand or SelectColorCommand or TextureCommand or TextCommand);

        var units = new List<(int Rank, int From, int To)>();
        int unitStart = preambleEnd;

        for (int i = preambleEnd; i <= lastDrawn; i++)
        {
            if (IsDrawn(commands[i].Command))
            {
                units.Add((rank(commands[i]), unitStart, i));
                unitStart = i + 1;
            }
        }

        var ordered = units.Select((unit, position) => (unit, position)).OrderBy(entry => entry.unit.Rank).ThenBy(entry => entry.position).Select(entry => entry.unit).ToList();

        if (ordered.SequenceEqual(units))
        {
            alreadyInOrder = true;
            return null;
        }

        // The scratch copy starts as the preamble alone and is rebuilt unit by unit.
        var scratch = NaplpsFormat.FromBytes(format.ToBytes(), format.SystemType);

        if (scratch.Commands.Count != commands.Count)
        {
            return null;
        }

        for (int i = scratch.Commands.Count - 1; i >= preambleEnd; i--)
        {
            scratch.RemoveCommand(i);
        }

        scratch.Reparse();

        var origin = Enumerable.Range(0, preambleEnd).ToList();

        void Add(int originalIndex)
        {
            var command = commands[originalIndex].Command;

            // In another place of the stream GL may hold another set than where this command
            // was. A 7-bit PDI command needs the PDI set there, a character the text set.
            if (command.OpCode is >= 0x20 and <= 0x7F && scratch.State.InUseTable[command.OpCode]?.CommandType != command.GetType())
            {
                byte shift = StreamCoding.IsSevenBitPdi(commands[originalIndex]) ? StreamCoding.ShiftOut : command is AsciiCharCommand ? StreamCoding.ShiftIn : (byte)0;

                if (shift != 0)
                {
                    scratch.AddCommand(shift);
                    origin.Add(-1);
                }
            }

            int before = scratch.Commands.Count;
            scratch.AddCommand(command.OpCode, new NaplpsOperands(command.Operands));

            if (scratch.Commands.Count == before + 1)
            {
                origin.Add(originalIndex);
            }
        }

        foreach (var unit in ordered)
        {
            for (int i = unit.From; i < unit.To; i++)
            {
                Add(i);
            }

            int added = scratch.Commands.Count;
            SetUpFor(scratch, commands[unit.To].State, commands[unit.To].Command.GetType(), Shape(commands[unit.To])[0]);
            origin.AddRange(Enumerable.Repeat(-1, scratch.Commands.Count - added));

            Add(unit.To);
        }

        for (int i = lastDrawn + 1; i < commands.Count; i++)
        {
            Add(i);
        }

        // A raster that is no longer followed by the commands that put the active field and
        // the logical pel back leaves its own in force at the end of the stream.
        int tail = scratch.Commands.Count;
        RestoreFieldAndPel(scratch, format.State);
        origin.AddRange(Enumerable.Repeat(-1, scratch.Commands.Count - tail));

        scratch.Reparse();

        if (scratch.Commands.Count != origin.Count)
        {
            return null;
        }

        // Exact: see Plan. A text run that shifts by a quarter of a step has moved.
        const float tolerance = 1e-6f;

        for (int i = 0; i < origin.Count; i++)
        {
            if (origin[i] < 0 || !IsDrawn(commands[origin[i]].Command))
            {
                continue;
            }

            var wanted = Shape(commands[origin[i]]);
            var actual = Shape(scratch.Commands[i]);

            if (actual.Length != wanted.Length
                || !actual.Zip(wanted).All(pair => MathF.Abs(pair.First.X - pair.Second.X) <= tolerance && MathF.Abs(pair.First.Y - pair.Second.Y) <= tolerance)
                || Look(scratch.Commands[i]) != Look(commands[origin[i]]))
            {
                return null;
            }
        }

        var coded = InDocumentCoding(format, scratch, origin);

        return Plan.Diff(format, coded.Stream, coded.Origin, []);
    }

    // ---- Coding for the document ---------------------------------------------------------

    /// <summary>A planned stream in the coding of the document. <see cref="Index"/> gives,
    /// for each command of the plan, its place in <see cref="Stream"/>.</summary>
    private sealed record Coded(NaplpsFormat Stream, List<int> Origin, int[] Index);

    /// <summary>
    /// The plans write PDI commands in the 8-bit form, and 8-bit operands even under a 7-bit
    /// opcode they kept. In a document made for a 7-bit channel that puts bytes above 0x7F
    /// into a file that had none. This codes those commands the 7-bit way: the high bit off,
    /// and SO in front and SI behind where GL holds the text set at that point. The result is
    /// decoded and held against the plan. When the document is not 7-bit, or the 7-bit form
    /// does not decode to the same picture, the plan is returned as it is.
    /// </summary>
    private static Coded InDocumentCoding(NaplpsFormat original, NaplpsFormat plan, List<int> origin)
    {
        var asPlanned = new Coded(plan, origin, [.. Enumerable.Range(0, plan.Commands.Count)]);

        if (!StreamCoding.IsSevenBit(original))
        {
            return asPlanned;
        }

        var commands = new List<(byte opcode, NaplpsOperands operands)>();
        var codedOrigin = new List<int>();
        var source = new List<int>();
        var index = new int[plan.Commands.Count];

        // SO written here and not yet answered: the plan decoded what follows with another
        // set in GL, so the shift back to that set goes in front of the next command that is
        // not coded here.
        (byte opcode, NaplpsOperands operands)? shiftBack = null;

        void Emit(byte opcode, NaplpsOperands operands, int from)
        {
            if (from >= 0)
            {
                index[from] = commands.Count;
            }

            commands.Add((opcode, operands));
            codedOrigin.Add(from >= 0 ? origin[from] : -1);
            source.Add(from);
        }

        for (int i = 0; i < plan.Commands.Count; i++)
        {
            var sequence = plan.Commands[i];
            byte opcode = sequence.Command.OpCode;
            var operands = sequence.Command.Operands;

            if (opcode >= 0x80)
            {
                // Written by the plan. Only a PDI command with numeric operands has a 7-bit form.
                if (opcode is < 0xA0 or > 0xBF || operands.Any(operand => operand < 0xC0))
                {
                    return asPlanned;
                }

                if (shiftBack == null && !StreamCoding.LeftIsPdi(sequence.State))
                {
                    // Text, mosaics or the supplementary set are in GL here: SO now, and the
                    // shift back to that set afterwards. A set the editor cannot name stays.
                    shiftBack = StreamCoding.ShiftTo(StreamCoding.Left(sequence.State));

                    if (shiftBack == null)
                    {
                        return asPlanned;
                    }

                    Emit(StreamCoding.ShiftOut, [], -1);
                }

                var sevenBit = StreamCoding.ToSevenBit(opcode, operands);
                Emit(sevenBit.opcode, sevenBit.operands, i);
                continue;
            }

            if (shiftBack is { } back)
            {
                Emit(back.opcode, back.operands, -1);
                shiftBack = null;
            }

            Emit(opcode, operands.Any(operand => operand >= 0x80) ? StreamCoding.ToSevenBit(opcode, operands).operands : new NaplpsOperands(operands), i);
        }

        if (shiftBack is { } last)
        {
            Emit(last.opcode, last.operands, -1);
        }

        var bytes = new List<byte>();

        foreach (var (opcode, operands) in commands)
        {
            bytes.Add(opcode);
            bytes.AddRange(operands);
        }

        var stream = NaplpsFormat.FromBytes([.. bytes], original.SystemType);

        if (stream.Commands.Count != commands.Count)
        {
            return asPlanned;
        }

        for (int i = 0; i < commands.Count; i++)
        {
            if (source[i] < 0)
            {
                continue;
            }

            var planned = plan.Commands[source[i]];
            var actual = stream.Commands[i];

            if (actual.Command.GetType() != planned.Command.GetType()
                || (IsDrawn(planned.Command) && (!Shape(actual).SequenceEqual(Shape(planned)) || Look(actual) != Look(planned))))
            {
                return asPlanned;
            }
        }

        return new Coded(stream, codedOrigin, index);
    }

    /// <summary>Select the color a shape was drawn in, in the color mode it was drawn in.</summary>
    private static void AddColor(NaplpsFormat scratch, NaplpsState from)
    {
        foreach (var (opcode, operands) in ColorCommands(scratch.State, from))
        {
            scratch.AddCommand(opcode, operands);
        }
    }

    /// <summary>The command, if one is needed, that takes a stream in state
    /// <paramref name="now"/> to the color selection of <paramref name="from"/>.</summary>
    private static List<(byte opcode, NaplpsOperands operands)> ColorCommands(NaplpsState now, NaplpsState from)
    {
        var commands = new List<(byte opcode, NaplpsOperands operands)>();
        bool addresses = now.ColorMapForeground != from.ColorMapForeground || now.ColorMapBackground != from.ColorMapBackground;

        switch (from.ColorMode)
        {
            case 0:
            {
                // The palette addresses first (they are not read in mode 0, but the next
                // SELECT COLOR with one operand brings the background address back to life),
                // then SELECT COLOR with no operand, which is color mode 0, then the color.
                // SET COLOR while a palette mode is in force would redefine a palette entry.
                if (addresses)
                {
                    commands.Add(NaplpsCommandBuilder.BuildSelectColor(from.ColorMapForeground, from.ColorMapBackground));
                }

                if (addresses || now.ColorMode != 0)
                {
                    commands.Add((NaplpsCommandBuilder.OpSelectColor, new NaplpsOperands()));
                }

                if (commands.Count > 0 || !now.Foreground.Equals(from.Foreground))
                {
                    commands.Add(NaplpsCommandBuilder.BuildSetColorRgb(from.Foreground.Green, from.Foreground.Red, from.Foreground.Blue, Math.Clamp((int)now.SingleByteValue, 1, 4)));
                }
            }
            break;

            case 1:
            {
                // One operand sets the drawing color only: the background address needs the
                // two-operand form first.
                if (now.ColorMapBackground != from.ColorMapBackground)
                {
                    commands.Add(NaplpsCommandBuilder.BuildSelectColor(from.ColorMapForeground, from.ColorMapBackground));
                }

                if (commands.Count > 0 || now.ColorMode != 1 || now.ColorMapForeground != from.ColorMapForeground)
                {
                    commands.Add(NaplpsCommandBuilder.BuildSelectColor(from.ColorMapForeground));
                }
            }
            break;

            default:
            {
                if (addresses || now.ColorMode != from.ColorMode)
                {
                    commands.Add(NaplpsCommandBuilder.BuildSelectColor(from.ColorMapForeground, from.ColorMapBackground));
                }
            }
            break;
        }

        return commands;
    }

    /// <summary>
    /// The commands that take a stream in state <paramref name="now"/> back to
    /// <paramref name="wanted"/> in everything a drawing command reads: operand widths and
    /// the logical pel, the color, the texture, the text attributes, the active field, the
    /// drawing point, and which set is in GL. Only what differs is written.
    /// </summary>
    private static List<(byte opcode, NaplpsOperands operands)> RestoreCommands(NaplpsState now, NaplpsState wanted)
    {
        var commands = new List<(byte opcode, NaplpsOperands operands)>();
        int width = Math.Max(1, (int)now.MultiByteValue);

        if (now.SingleByteValue != wanted.SingleByteValue || now.MultiByteValue != wanted.MultiByteValue
            || now.Dimensionality != wanted.Dimensionality || now.LogicalPel != wanted.LogicalPel)
        {
            commands.Add(NaplpsCommandBuilder.BuildDomain(wanted.SingleByteValue, wanted.MultiByteValue, wanted.Dimensionality, new Vector3(wanted.LogicalPel.X, wanted.LogicalPel.Y, 0)));
            width = Math.Max(1, (int)wanted.MultiByteValue);
        }

        commands.AddRange(ColorCommands(now, wanted));

        if (!now.Texture.Equals(wanted.Texture))
        {
            commands.Add(NaplpsCommandBuilder.BuildTexture((byte)wanted.Texture.LineTexture, wanted.Texture.ShouldHighlight, (byte)wanted.Texture.TexturePattern, wanted.Texture.MaskSize, width));
        }

        if (now.CharSize != wanted.CharSize || now.TextRotation != wanted.TextRotation || now.TextPath != wanted.TextPath
            || now.TextSpacing != wanted.TextSpacing || now.TextInterrowSpacing != wanted.TextInterrowSpacing)
        {
            commands.Add(NaplpsCommandBuilder.BuildText(wanted.CharSize.X, wanted.CharSize.Y, wanted.TextSpacing, wanted.TextPath, wanted.TextRotation, wanted.TextInterrowSpacing, multiByteValue: width));
        }

        bool fieldWritten = false;

        if (!SameField(now.Field, wanted.Field))
        {
            commands.Add(wanted.Field.IsSet ? NaplpsCommandBuilder.BuildField(wanted.Field.Origin, wanted.Field.Dimensions, width) : NaplpsCommandBuilder.BuildField(multiByteValue: width));
            fieldWritten = true;
        }

        // FIELD moves the drawing point, so the point comes after it.
        if (fieldWritten || MathF.Abs(now.Pen.X - wanted.Pen.X) > 1e-6f || MathF.Abs(now.Pen.Y - wanted.Pen.Y) > 1e-6f)
        {
            commands.Add((NaplpsCommandBuilder.OpPointSetAbsolute, NaplpsEncoder.EncodeVertex2D(wanted.Pen.X, wanted.Pen.Y, width)));
        }

        // Which set is in GL: text, PDI, mosaics or the supplementary set.
        if (StreamCoding.Left(wanted) != StreamCoding.Left(now) && StreamCoding.ShiftTo(StreamCoding.Left(wanted)) is { } shift)
        {
            commands.Add(shift);
        }

        return commands;
    }

    // ---- Insert at a place in the stream --------------------------------------------------

    /// <summary>An insertion, ready to run through the undo manager. <see cref="After"/> is
    /// the index just past the inserted commands: the stream up to there is the picture as
    /// it was at the insertion point, plus what was inserted.</summary>
    public sealed record InsertEdit(IEditorAction Action, int After);

    /// <summary>
    /// Plan putting <paramref name="commands"/> (what a tool wrote: 8-bit PDI commands and
    /// characters) into the stream in front of the command at <paramref name="index"/>, so
    /// that they are drawn at that point of the picture's build-up and every shape after
    /// them comes out as it did before.
    ///
    /// The commands that follow were decoded in the state the stream had at that point, and
    /// the new ones change it (the drawing point, the color, the pen size). First the plan
    /// tries the insertion alone; a shape that only starts in the wrong place is fixed by
    /// setting the drawing point in front of it. If shapes still differ, the state is put
    /// back right after the inserted commands. Null when the picture cannot be kept.
    /// </summary>
    public static InsertEdit? PlanInsert(NaplpsFormat format, int index, IReadOnlyList<(byte opcode, NaplpsOperands operands)> commands)
    {
        if (!CanEdit(format) || commands.Count == 0 || index < 0 || index >= format.Commands.Count)
        {
            return null;
        }

        var at = format.Commands[index].State;

        // A character is only a character while the text set is in GL.
        var block = new List<(byte opcode, NaplpsOperands operands)>(commands.Count + 1);
        bool leftIsText = StreamCoding.LeftIsText(at);

        foreach (var (opcode, operands) in commands)
        {
            if (opcode is >= 0x20 and <= 0x7F && !leftIsText)
            {
                block.Add((StreamCoding.ShiftIn, []));
                leftIsText = true;
            }
            else if (opcode == StreamCoding.ShiftOut)
            {
                leftIsText = false;
            }
            else if (opcode == StreamCoding.ShiftIn)
            {
                leftIsText = true;
            }

            block.Add((opcode, new NaplpsOperands(operands)));
        }

        foreach (bool restore in new[] { false, true })
        {
            var plan = new Plan(format);
            plan.InsertNew(index, block);

            if (restore)
            {
                plan.RestoreAfter(index + block.Count, at);
            }

            if (plan.Settle(checkLook: true) && plan.EndsAsBefore())
            {
                return plan.ToInsertEdit(index + block.Count - 1);
            }
        }

        return null;
    }

    /// <summary>
    /// Operands of a command that is not all coordinates, for a stream of another coordinate
    /// width. The incremental line and polygon start with one coordinate (the step) followed
    /// by move values; everything else is copied as it is.
    /// </summary>
    private static NaplpsOperands RecodeStep(Piece piece, int width)
    {
        bool hasStep = piece.CommandType == typeof(IncrementalLineCommand) || piece.CommandType == typeof(IncrementalPolygonFilledCommand);

        if (!hasStep || piece.Width == width || piece.Operands.Count < piece.Width)
        {
            return new NaplpsOperands(piece.Operands);
        }

        var (stepX, stepY) = NaplpsEncoder.DecodeVertex2D(piece.Operands, 0, piece.Width);
        var result = NaplpsEncoder.EncodeVertex2D(stepX, stepY, width);
        result.AddRange(piece.Operands.Skip(piece.Width));

        return result;
    }

    /// <summary>
    /// A scratch copy being edited toward a target picture.
    /// </summary>
    private sealed class Plan
    {
        private readonly NaplpsFormat _original;
        private readonly NaplpsFormat _scratch;

        /// <summary>For each scratch command, its index in the original, or -1 if added.</summary>
        private readonly List<int> _origin;

        /// <summary>Original index of each drawn command that must survive, with where it
        /// has to be and how it has to look.</summary>
        private readonly Dictionary<int, (Vector3[] Shape, string Look)> _wanted = [];

        private readonly float _tolerance;

        /// <summary>False when decoding the copy did not give the same commands back, in
        /// which case no index in it can be trusted.</summary>
        private readonly bool _faithful;

        public Plan(NaplpsFormat original)
        {
            _original = original;
            _scratch = NaplpsFormat.FromBytes(original.ToBytes(), original.SystemType);
            _faithful = _scratch.Commands.Count == original.Commands.Count;
            _origin = [.. Enumerable.Range(0, original.Commands.Count)];

            for (int i = 0; i < original.Commands.Count; i++)
            {
                if (IsDrawn(original.Commands[i].Command))
                {
                    _wanted[i] = (Shape(original.Commands[i]), Look(original.Commands[i]));
                }
            }

            // Coordinates here are exact binary fractions, so a correct edit matches exactly.
            // No fraction of a coordinate step is let through: text advances by the width of a
            // character, which can be a quarter of a step, and a run that shifts by that much
            // has moved.
            _tolerance = 1e-6f;
        }

        public void Want(int originalIndex, Vector3[] shape)
        {
            if (_wanted.TryGetValue(originalIndex, out var current))
            {
                _wanted[originalIndex] = (shape, current.Look);
            }
        }

        public void Replace(int scratchIndex, byte opcode, NaplpsOperands operands)
        {
            if (!_faithful)
            {
                return;
            }

            _scratch.RemoveCommand(scratchIndex);
            _scratch.InsertCoded(scratchIndex, opcode, operands);
        }

        public void Remove(int scratchIndex)
        {
            if (!_faithful)
            {
                return;
            }

            _wanted.Remove(_origin[scratchIndex]);
            _scratch.RemoveCommand(scratchIndex);
            _origin.RemoveAt(scratchIndex);
        }

        private void Insert(int scratchIndex, byte opcode, NaplpsOperands operands)
        {
            _scratch.InsertCoded(scratchIndex, opcode, operands);
            _origin.Insert(scratchIndex, -1);
        }

        /// <summary>Put new commands (none of them one of the original's) in front of the
        /// command at <paramref name="scratchIndex"/>.</summary>
        public void InsertNew(int scratchIndex, IReadOnlyList<(byte opcode, NaplpsOperands operands)> commands)
        {
            if (!_faithful)
            {
                return;
            }

            for (int i = 0; i < commands.Count; i++)
            {
                Insert(scratchIndex + i, commands[i].opcode, new NaplpsOperands(commands[i].operands));
            }
        }

        /// <summary>In front of the command at <paramref name="scratchIndex"/>, write what
        /// takes the state the stream has there back to <paramref name="wanted"/>.</summary>
        public void RestoreAfter(int scratchIndex, NaplpsState wanted)
        {
            if (!_faithful)
            {
                return;
            }

            _scratch.Reparse();

            if (_scratch.Commands.Count != _origin.Count || scratchIndex >= _scratch.Commands.Count)
            {
                return;
            }

            var commands = RestoreCommands(_scratch.Commands[scratchIndex].State, wanted);

            for (int i = 0; i < commands.Count; i++)
            {
                Insert(scratchIndex + i, commands[i].opcode, commands[i].operands);
            }
        }

        /// <summary>The settled plan as an insertion. <paramref name="lastInserted"/> is the
        /// scratch index of the last command that was inserted at the insertion point.</summary>
        public InsertEdit? ToInsertEdit(int lastInserted)
        {
            var coded = InDocumentCoding(_original, _scratch, _origin);
            var edit = Diff(_original, coded.Stream, coded.Origin, []);

            return edit == null ? null : new InsertEdit(edit.Action, coded.Index[lastInserted] + 1);
        }

        /// <summary>
        /// Decode, compare with the target, set the drawing point where a command starts in
        /// the wrong place, and repeat. True when every wanted command is where it should be
        /// (and, with <paramref name="checkLook"/>, painted as it was).
        /// </summary>
        public bool Settle(bool checkLook = false)
        {
            if (!_faithful)
            {
                return false;
            }

            int lastWrong = -1;
            Vector3 lastTarget = default;

            // Each pass fixes one command; a stream cannot need more passes than it has commands.
            for (int pass = 0; pass <= _original.Commands.Count + 1; pass++)
            {
                _scratch.Reparse();

                if (_scratch.Commands.Count != _origin.Count)
                {
                    return false;
                }

                int wrong = FirstMisplaced(out var target);

                if (wrong < 0)
                {
                    return !checkLook || LooksUnchanged();
                }

                var actualStart = Shape(_scratch.Commands[wrong])[0];

                // It starts in the right place and still differs: not a drawing-point problem.
                // A raster starts where FIELD left the drawing point: POINT SET does not place it.
                if (Near(actualStart, target) || _scratch.Commands[wrong].Command is IncrementalPointCommand)
                {
                    return false;
                }

                // The same command, wanted in the same place, straight after it was put there:
                // setting the drawing point does not move it.
                if (wrong == lastWrong && Near(target, lastTarget))
                {
                    return false;
                }

                lastWrong = wrong;
                lastTarget = target;

                int width = Math.Max(1, (int)_scratch.Commands[wrong].State.MultiByteValue);
                var position = NaplpsEncoder.EncodeVertex2D(target.X, target.Y, width);

                int anchor = FreeAnchorBefore(wrong);

                if (anchor >= 0)
                {
                    Replace(anchor, NaplpsCommandBuilder.OpPointSetAbsolute, NaplpsEncoder.EncodeVertex2D(target.X, target.Y, Math.Max(1, (int)_scratch.Commands[anchor].State.MultiByteValue)));
                }
                else
                {
                    Insert(wrong, NaplpsCommandBuilder.OpPointSetAbsolute, position);
                }
            }

            return false;
        }

        /// <summary>First drawn command that is not where it is wanted, and where it has to start.</summary>
        private int FirstMisplaced(out Vector3 target)
        {
            for (int i = 0; i < _scratch.Commands.Count; i++)
            {
                if (_origin[i] < 0 || !_wanted.TryGetValue(_origin[i], out var wanted))
                {
                    continue;
                }

                var actual = Shape(_scratch.Commands[i]);

                if (actual.Length != wanted.Shape.Length || !actual.Zip(wanted.Shape).All(pair => Near(pair.First, pair.Second)))
                {
                    target = wanted.Shape[0];
                    return i;
                }
            }

            target = default;
            return -1;
        }

        /// <summary>
        /// True when the edited stream ends in the state the original ends in, as far as it
        /// decides how commands added later are coded and drawn: the operand widths, the
        /// logical pel and the active field. Call after <see cref="Settle"/>.
        /// </summary>
        public bool EndsAsBefore()
        {
            var before = _original.State;
            var after = _scratch.State;

            return before.MultiByteValue == after.MultiByteValue && before.SingleByteValue == after.SingleByteValue
                && before.Dimensionality == after.Dimensionality && before.LogicalPel == after.LogicalPel
                && before.Field.IsSet == after.Field.IsSet
                && (!before.Field.IsSet || (before.Field.Origin == after.Field.Origin && before.Field.Dimensions == after.Field.Dimensions));
        }

        private bool LooksUnchanged()
        {
            for (int i = 0; i < _scratch.Commands.Count; i++)
            {
                if (_origin[i] >= 0 && _wanted.TryGetValue(_origin[i], out var wanted) && Look(_scratch.Commands[i]) != wanted.Look)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// A POINT SET ABSOLUTE that serves only the command at <paramref name="index"/>: it
        /// sits after the last drawn command before it, so nothing else is drawn from it.
        /// </summary>
        private int FreeAnchorBefore(int index)
        {
            for (int i = index - 1; i >= 0; i--)
            {
                var command = _scratch.Commands[i].Command;

                if (command is PointSetAbsoluteCommand)
                {
                    return i;
                }

                // Anything that draws, or moves the drawing point some other way, ends the search.
                if (IsDrawn(command) || command is not (SelectColorCommand or TextureCommand or TextCommand or SetColorCommand))
                {
                    return -1;
                }
            }

            return -1;
        }

        private bool Near(Vector3 a, Vector3 b) => MathF.Abs(a.X - b.X) <= _tolerance && MathF.Abs(a.Y - b.Y) <= _tolerance;

        /// <summary>The smallest run of the original that differs from the scratch copy,
        /// as one undoable action.</summary>
        public SelectionEdit? ToEdit(IEnumerable<int> selectedOriginalIndices)
        {
            var coded = InDocumentCoding(_original, _scratch, _origin);

            return Diff(_original, coded.Stream, coded.Origin, selectedOriginalIndices);
        }

        /// <summary>
        /// The smallest run of <paramref name="original"/> that differs from
        /// <paramref name="edited"/>, as one undoable action that also records, for each
        /// command of the new run, which original command it is.
        /// </summary>
        public static SelectionEdit? Diff(NaplpsFormat original, NaplpsFormat edited, List<int> origin, IEnumerable<int> selectedOriginalIndices)
        {
            var before = original.Commands.Select(Coded).ToList();
            var after = edited.Commands.Select(Coded).ToList();

            int prefix = 0;

            while (prefix < before.Count && prefix < after.Count && origin[prefix] == prefix && SameCoding(before[prefix], after[prefix]))
            {
                prefix++;
            }

            int suffix = 0;

            while (suffix < before.Count - prefix && suffix < after.Count - prefix
                && origin[^(suffix + 1)] == before.Count - 1 - suffix
                && SameCoding(before[^(suffix + 1)], after[^(suffix + 1)]))
            {
                suffix++;
            }

            if (prefix == before.Count && prefix == after.Count)
            {
                return null;
            }

            int beforeLength = before.Count - prefix - suffix;
            int afterLength = after.Count - prefix - suffix;

            var action = new ReplaceRangeAction(prefix, before.Skip(prefix).Take(beforeLength), after.Skip(prefix).Take(afterLength))
            {
                // Positions inside the replaced run; a command that came from outside it
                // cannot happen (the run covers every difference), -1 marks an added one.
                Origin = [.. origin.Skip(prefix).Take(afterLength).Select(o => o >= prefix && o < prefix + beforeLength ? o - prefix : -1)],
            };

            var wantedSelection = selectedOriginalIndices.ToHashSet();
            var selection = Enumerable.Range(0, origin.Count).Where(i => origin[i] >= 0 && wantedSelection.Contains(origin[i])).ToList();

            return new SelectionEdit(action, selection);
        }

        private static (byte opcode, NaplpsOperands operands) Coded(NaplpsSequence sequence) => (sequence.Command.OpCode, sequence.Command.Operands);

        private static bool SameCoding((byte opcode, NaplpsOperands operands) a, (byte opcode, NaplpsOperands operands) b)
        {
            return a.opcode == b.opcode && a.operands.SequenceEqual(b.operands);
        }
    }
}
