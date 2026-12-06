// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

using System.Diagnostics;
using System.IO.Compression;
using NAPLPS.Commands;
using SixLabors.ImageSharp.PixelFormats;

namespace NAPLPSTests.Visual;

/// <summary>
/// Runs a NAPLPS page through the decoder the Prodigy client drew with, and returns the frame
/// it leaves on the screen.
///
/// The client did not rasterize NAPLPS itself. It loaded the Microstar MVDI decoder together
/// with a screen driver. The same decoder shipped as a stand-alone page viewer for the people
/// who made Prodigy pages: MVDI.COM (loader), MVDI.PLP (decoder), VGA640.SCR (the screen
/// driver; the same file as the client's DRIVER.SCR) and PBO.EXE ("Play Back an Object").
/// Those four files are not part of this repository. Point NAPLPS_MVDI_DIR at a folder that
/// holds them, and have DOSBox-X on the PATH (or its path in NAPLPS_DOSBOX).
///
/// DOSBox-X runs without a window, records the screen to an AVI, and a key press scripted
/// with AUTOTYPE ends the viewer. The frame is read from the last key frame of the recording.
/// </summary>
internal static class MvdiCapture
{
    public const int Width = 640;
    public const int Height = 480;

    private static readonly string[] ViewerFiles = ["MVDI.COM", "MVDI.PLP", "VGA640.SCR", "PBO.EXE"];

    /// <summary>The folder with the viewer, or null with the reason it cannot be used.</summary>
    public static string? FindViewer(out string reason)
    {
        var dir = Environment.GetEnvironmentVariable("NAPLPS_MVDI_DIR");

        if (string.IsNullOrWhiteSpace(dir))
        {
            reason = "NAPLPS_MVDI_DIR is not set";
            return null;
        }

        foreach (var file in ViewerFiles)
        {
            if (!System.IO.File.Exists(Path.Combine(dir, file)))
            {
                reason = $"{file} is not in {dir}";
                return null;
            }
        }

        reason = string.Empty;
        return dir;
    }

    public static string DosBox => Environment.GetEnvironmentVariable("NAPLPS_DOSBOX") is { Length: > 0 } path ? path : "dosbox-x";

    /// <summary>A folder DOSBox-X mounts as drive C: the viewer and nothing else.</summary>
    public static string PrepareWorkDir(string viewerDir, string workDir)
    {
        Directory.CreateDirectory(workDir);

        foreach (var file in ViewerFiles)
        {
            System.IO.File.Copy(Path.Combine(viewerDir, file), Path.Combine(workDir, file), overwrite: true);
        }

        return workDir;
    }

    /// <summary>
    /// The page as a Prodigy page element object, which is what PBO plays: an 11-character
    /// object ID, the object type, the total length, and one presentation data segment that
    /// holds the NAPLPS.
    /// </summary>
    public static byte[] WrapAsObject(string id, byte[] naplps)
    {
        if (id.Length != 8)
        {
            throw new ArgumentException("The object name is 8 characters.", nameof(id));
        }

        int total = 18 + 4 + naplps.Length;
        int segment = 4 + naplps.Length;

        if (total > ushort.MaxValue)
        {
            throw new ArgumentException("The page is too long for one object.", nameof(naplps));
        }

        var bytes = new List<byte>(total);
        bytes.AddRange(System.Text.Encoding.ASCII.GetBytes(id + "BDY"));
        bytes.AddRange([0x00, 0x08, (byte)(total & 0xFF), (byte)(total >> 8), 0x00, 0x00, 0x00]);
        bytes.AddRange([0x51, (byte)(segment & 0xFF), (byte)(segment >> 8), 0x01]);
        bytes.AddRange(naplps);

        return [.. bytes];
    }

    /// <summary>
    /// True when the file is a Prodigy object already (a page element or page template object
    /// as the service stored it), not a bare NAPLPS stream: 11 printable characters of object
    /// ID, a zero, the object type, and the length of the whole file.
    /// </summary>
    public static bool IsObject(byte[] file)
    {
        if (file.Length < 22 || file[11] != 0x00 || file[12] is not (0x04 or 0x08 or 0x0C))
        {
            return false;
        }

        for (int i = 0; i < 11; i++)
        {
            if (file[i] < 0x20 || file[i] > 0x7E)
            {
                return false;
            }
        }

        return (file[13] | (file[14] << 8)) == file.Length;
    }

    /// <summary>True when the file is a recipe list of the Prodigy page editor, which the viewer does not play.</summary>
    public static bool IsRecipe(byte[] file)
    {
        return file.Length >= 7 && System.Text.Encoding.ASCII.GetString(file, 0, 7) == "GCULIST";
    }

    /// <summary>How long the page takes to show: the sum of its WAIT commands, in seconds.</summary>
    public static double WaitSeconds(NaplpsFormat format)
    {
        int tenths = 0;

        foreach (var sequence in format.Commands)
        {
            if (sequence.Command is WaitCommand { IsValid: true } wait)
            {
                tenths += wait.WaitTime + wait.WaitTimes.Sum(t => (int)t);
            }
        }

        return tenths / 10.0;
    }

    /// <summary>
    /// Play one page in the viewer and return its frame, 640 by 480, row by row from the top.
    /// <paramref name="id"/> is an 8-character name that is unique in <paramref name="workDir"/>.
    /// <paramref name="page"/> is a bare NAPLPS stream, or a Prodigy object, which is played
    /// as it is.
    /// </summary>
    public static Rgba32[] Capture(string workDir, string captureDir, string id, byte[] page, double waitSeconds)
    {
        // Each page in a folder of its own: two examples can hold objects of the same name.
        string folder = Path.Combine(workDir, id);
        Directory.CreateDirectory(folder);

        string file = IsObject(page)
            ? System.Text.Encoding.ASCII.GetString(page, 0, 8).TrimEnd() + "." + System.Text.Encoding.ASCII.GetString(page, 8, 3).TrimEnd()
            : id + ".BDY";

        System.IO.File.WriteAllBytes(Path.Combine(folder, file), IsObject(page) ? page : WrapAsObject(id, page));

        if (Directory.Exists(captureDir))
        {
            Directory.Delete(captureDir, recursive: true);
        }

        Directory.CreateDirectory(captureDir);

        // The recording holds a key frame every 300 frames, 5 seconds apart. The page must be
        // complete for at least that long before the key press ends the viewer.
        int delay = (int)Math.Ceiling(waitSeconds) + 8;

        // AUTOTYPE waits 30 seconds at most before its first key; a comma adds one more pace.
        string keys = delay <= 30
            ? $"-w {delay} -p 1 esc enter"
            : $"-w 30 -p 10 {string.Concat(Enumerable.Repeat(", ", (delay - 30 + 9) / 10))}esc enter";

        string conf = Path.Combine(captureDir, "run.conf");

        System.IO.File.WriteAllText(conf, $"""
            [sdl]
            output=surface
            [dosbox]
            captures={captureDir}
            quit warning=false
            machine=svga_s3
            [render]
            aspect=false
            scaler=none
            [cpu]
            cycles=max
            [autoexec]
            mount c "{workDir}"
            c:
            AUTOTYPE {keys}
            DX-CAPTURE /V MVDI +pMVDI.PLP vga640.scr PBO {id}\{file}
            exit

            """);

        var start = new ProcessStartInfo(DosBox)
        {
            WorkingDirectory = workDir,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        foreach (var argument in new[] { "-conf", conf, "-silent", "-fastlaunch", "-nomenu", "-nogui", "-exit" })
        {
            start.ArgumentList.Add(argument);
        }

        using (var process = Process.Start(start) ?? throw new InvalidOperationException($"{DosBox} did not start."))
        {
            // Nobody reads the log: drain it so a full pipe cannot stop the emulator.
            process.OutputDataReceived += (_, _) => { };
            process.ErrorDataReceived += (_, _) => { };
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();

            if (!process.WaitForExit((delay + 60) * 1000))
            {
                process.Kill(entireProcessTree: true);
                throw new TimeoutException($"The viewer did not finish {id} in {delay + 60} seconds.");
            }
        }

        string recording = Path.Combine(captureDir, "pbo_000.avi");

        if (!System.IO.File.Exists(recording))
        {
            throw new InvalidOperationException($"The viewer did not go to graphics for {id}: it rejected the object.");
        }

        var frame = LastKeyFrame(System.IO.File.ReadAllBytes(recording));

        Directory.Delete(captureDir, recursive: true);
        Directory.Delete(folder, recursive: true);

        return frame;
    }

    /// <summary>
    /// The last key frame of a DOSBox ZMBV recording. A key frame holds the whole picture and
    /// its own zlib stream, so it decodes without the frames before it.
    /// </summary>
    internal static Rgba32[] LastKeyFrame(byte[] avi)
    {
        if (avi.Length < 12 || avi[0] != 'R' || avi[1] != 'I' || avi[2] != 'F' || avi[3] != 'F')
        {
            throw new InvalidDataException("Not an AVI recording.");
        }

        int width = 0, height = 0;
        (int Offset, int Length) key = (-1, 0);

        void Walk(int start, int end)
        {
            int position = start;

            while (position + 8 <= end)
            {
                string kind = System.Text.Encoding.ASCII.GetString(avi, position, 4);
                int size = BitConverter.ToInt32(avi, position + 4);
                int body = position + 8;

                if (size < 0 || body + size > avi.Length)
                {
                    return;
                }

                switch (kind)
                {
                    case "LIST":
                    {
                        Walk(body + 4, body + size);
                    }
                    break;

                    case "avih":
                    {
                        width = BitConverter.ToInt32(avi, body + 32);
                        height = BitConverter.ToInt32(avi, body + 36);
                    }
                    break;

                    case "00dc":
                    case "00db":
                    {
                        // Bit 0 of the first byte marks a key frame.
                        if (size > 7 && (avi[body] & 1) != 0)
                        {
                            key = (body, size);
                        }
                    }
                    break;
                }

                position = body + size + (size & 1);
            }
        }

        Walk(12, avi.Length);

        if (key.Offset < 0)
        {
            throw new InvalidDataException("The recording has no key frame.");
        }

        if (width != Width || height != Height)
        {
            throw new InvalidDataException($"The recording is {width} by {height}; the viewer draws {Width} by {Height}.");
        }

        // Key frame header: flags, version (2), compression, pixel format, block size (2).
        int compression = avi[key.Offset + 3];
        int format = avi[key.Offset + 4];
        int bytesPerPixel = format switch
        {
            4 => 1,
            8 => 4,
            _ => throw new NotSupportedException($"ZMBV pixel format {format}.")
        };

        int paletteLength = format == 4 ? 768 : 0;
        var raw = new byte[paletteLength + width * height * bytesPerPixel];
        var payload = new MemoryStream(avi, key.Offset + 7, key.Length - 7);

        if (compression == 1)
        {
            // The stream is flushed after the frame, not ended: read what the frame holds and stop.
            using var inflate = new ZLibStream(payload, CompressionMode.Decompress);
            inflate.ReadExactly(raw);
        }
        else
        {
            payload.ReadExactly(raw);
        }

        var pixels = new Rgba32[width * height];

        for (int i = 0; i < pixels.Length; i++)
        {
            if (format == 4)
            {
                int entry = raw[paletteLength + i] * 3;
                pixels[i] = new Rgba32(raw[entry], raw[entry + 1], raw[entry + 2], 255);
            }
            else
            {
                // Blue, green, red, unused.
                pixels[i] = new Rgba32(raw[i * 4 + 2], raw[i * 4 + 1], raw[i * 4], 255);
            }
        }

        return pixels;
    }
}
