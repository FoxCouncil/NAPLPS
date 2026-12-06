// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

namespace NAPLPSTests.File;

/// <summary>
/// <see cref="NaplpsFormat.Reparse"/> runs after every editor undo and mid-stream edit, so on
/// an unedited file it must change nothing: same bytes, same commands, same sequence objects.
/// </summary>
[TestClass]
public class ReparseTests
{
    private static string ExamplesDir => Path.Combine(AppContext.BaseDirectory, "examples");

    [TestMethod]
    public void Reparse_OfEveryExample_ChangesNothing()
    {
        var failures = new List<string>();
        int checkedFiles = 0;

        foreach (var path in Directory.GetFiles(ExamplesDir, "*", SearchOption.AllDirectories).Where(f => Path.GetExtension(f).Equals(".nap", StringComparison.OrdinalIgnoreCase)).OrderBy(f => f, StringComparer.Ordinal))
        {
            string name = Path.GetRelativePath(ExamplesDir, path);
            var format = NaplpsFormat.FromFile(path);

            var bytes = format.ToBytes();
            var sequences = format.Commands.ToList();
            var types = sequences.Select(sequence => sequence.Command.GetType()).ToList();
            var systemType = format.SystemType;
            bool sevenBit = format.Is7Bit;
            int errors = format.Errors.Count;

            format.Reparse();
            checkedFiles++;

            if (!bytes.AsSpan().SequenceEqual(format.ToBytes()))
            {
                failures.Add($"{name}: bytes changed");
            }
            else if (format.Commands.Count != sequences.Count)
            {
                failures.Add($"{name}: {sequences.Count} commands became {format.Commands.Count}");
            }
            else if (!format.Commands.SequenceEqual(sequences))
            {
                failures.Add($"{name}: sequence objects were replaced");
            }
            else if (!format.Commands.Select(sequence => sequence.Command.GetType()).SequenceEqual(types))
            {
                failures.Add($"{name}: command types changed");
            }
            else if (format.SystemType != systemType || format.Is7Bit != sevenBit || format.Errors.Count != errors)
            {
                failures.Add($"{name}: system type, bit width or error count changed");
            }
        }

        Assert.IsGreaterThan(300, checkedFiles, "the example corpus was not found");
        Assert.IsEmpty(failures, string.Join("; ", failures.Take(10)));
    }

    [TestMethod]
    public void Reparse_OfANewFile_KeepsItEmptyAndEditable()
    {
        var format = NaplpsFormat.New();
        var bytes = format.ToBytes();

        format.Reparse();

        CollectionAssert.AreEqual(bytes, format.ToBytes());

        format.AddCommand(NaplpsCommandBuilder.OpPointSetAbsolute, NaplpsEncoder.EncodeVertex2D(0.5f, 0.25f));

        Assert.AreEqual(0.5f, format.State.Pen.X, 1e-6f);
        Assert.AreEqual(0.25f, format.State.Pen.Y, 1e-6f);
    }

    [TestMethod]
    public void AddCommand_ExecutesShiftOutAndShiftIn_AsTheDecoderDoes()
    {
        // SO puts the PDI set in GL: 0x24 is then POINT SET ABS, not '$'. SI puts the text
        // set back. The format in memory must hold what its own bytes decode to.
        var format = NaplpsFormat.New();
        format.AddCommand(0x0E);
        format.AddCommand(NaplpsCommandBuilder.OpPointSetAbsolute & 0x7F, new NaplpsOperands { 0x49, 0x49, 0x49 });
        format.AddCommand(0x0F);
        format.AddCommand((byte)'H');

        var decoded = NaplpsFormat.FromBytes(format.ToBytes());

        Assert.HasCount(decoded.Commands.Count, format.Commands);
        Assert.IsInstanceOfType<PointSetAbsoluteCommand>(format.Commands[^3].Command);
        Assert.IsInstanceOfType<AsciiCharCommand>(format.Commands[^1].Command);

        for (int i = 0; i < format.Commands.Count; i++)
        {
            Assert.AreEqual(decoded.Commands[i].Command.GetType(), format.Commands[i].Command.GetType(), $"command {i}");
        }
    }

    [TestMethod]
    public void InsertCoded_ThenReparse_GivesTheCommandTheStreamHoldsAtThatPlace()
    {
        // The stream ends with the PDI set in GL. A character inserted in front of the SO
        // is a character there, whatever the end of the stream would make of its code.
        var format = NaplpsFormat.New();

        // Not straight after the NSR that opens a new file: NSR takes the bytes after it.
        format.AddCommand(NaplpsCommandBuilder.OpPointSetAbsolute, new NaplpsOperands { 0xC9, 0xC9, 0xC9 });
        int start = format.Commands.Count;
        format.AddCommand(0x0E);
        format.AddCommand(NaplpsCommandBuilder.OpPointSetAbsolute & 0x7F, new NaplpsOperands { 0x49, 0x49, 0x49 });

        format.InsertCoded(start, (byte)'H');
        format.InsertCoded(start + 3, NaplpsCommandBuilder.OpLineAbsolute & 0x7F, new NaplpsOperands { 0x52, 0x52, 0x52 });
        format.Reparse();

        Assert.IsInstanceOfType<AsciiCharCommand>(format.Commands[start].Command, "the character in front of SO");
        Assert.IsInstanceOfType<PointSetAbsoluteCommand>(format.Commands[start + 2].Command);
        Assert.IsInstanceOfType<LineAbsoluteCommand>(format.Commands[start + 3].Command, "the 7-bit line after SO");

        var decoded = NaplpsFormat.FromBytes(format.ToBytes());
        Assert.HasCount(decoded.Commands.Count, format.Commands);
    }

    [TestMethod]
    [DataRow(NaplpsSystemType.NAPLPS)]
    [DataRow(NaplpsSystemType.Telidon)]
    [DataRow(NaplpsSystemType.Prodigy)]
    public void NewFile_DecodesInMemoryForTheSystemItIsMadeFor(NaplpsSystemType systemType)
    {
        var format = NaplpsFormat.New(systemType);
        Assert.AreEqual(systemType, format.State.SystemType, "the state of a new file");

        // FIELD is one of the commands that depend on the system: for Prodigy the text cursor
        // goes to the field's origin, for the others to its top edge. What is appended in
        // memory must land where a decode of the same bytes puts it.
        var field = NaplpsCommandBuilder.BuildField(new System.Numerics.Vector3(0.25f, 0.25f, 0), new System.Numerics.Vector3(0.25f, 0.125f, 0));
        format.AddCommand(field.opcode, field.operands);
        var inMemory = format.State.Pen;

        format.Reparse();

        Assert.AreEqual(systemType, format.State.SystemType, "the state after a decode");
        Assert.AreEqual(inMemory, format.State.Pen, "the text cursor after FIELD");
    }
}
