using System;
using System.IO;
using System.Linq;

// Optional carrier for Phoenix releases that run voice in a separate process.
internal static class Media
{
    const string Dll = "discord_media_core.dll";
    const string Original = "phoenix_drover_media_original.dll";
    const string Record = "phoenix-drover-media.hashes";
    static string Hash(string path) { return Package.Hash(File.ReadAllBytes(path)); }
    internal static bool Required(string dir) { return File.Exists(Path.Combine(dir, "discord_media.exe")); }
    internal static bool Owned(string dir) { return File.Exists(Path.Combine(dir, Record)); }
    internal static bool Installed(string dir) {
        if (!Required(dir) && !Owned(dir)) return true;
        try { Validate(dir); return true; } catch { return false; }
    }
    internal static void Validate(string dir) {
        var lines = File.ReadAllLines(Path.Combine(dir, Record));
        if (lines.Length != 2 || Hash(Path.Combine(dir, Original)) != lines[0]
            || Hash(Path.Combine(dir, Dll)) != lines[1]
            || lines[1] != Package.Hash(Package.Bytes(Dll)))
            throw new IOException("Media files changed. Your original media backup has been retained; restore it manually before reinstalling.");
    }
    internal static void Install(string dir) {
        if (!Required(dir)) return;
        if (Owned(dir) || File.Exists(Path.Combine(dir, Original)) || File.Exists(Path.Combine(dir, "phoenix-drover-media.json")))
            throw new IOException("A media backup already exists. Restore the previous media repair before installing.");
        string media = Path.Combine(dir, Dll), original = Path.Combine(dir, Original);
        if (!Supports(media)) throw new IOException("This Phoenix media library has an unsupported interface. No media files were changed.");
        var bytes = Package.Bytes(Dll);
        var hash = Hash(media);
        File.Copy(media, original);
        try {
            File.WriteAllLines(Path.Combine(dir, Record), new[] { hash, Package.Hash(bytes) });
            File.WriteAllBytes(media, bytes);
            Validate(dir);
        } catch {
            File.Copy(original, media, true);
            File.Delete(Path.Combine(dir, Record));
            File.Delete(original);
            throw;
        }
    }
    internal static void Remove(string dir) {
        if (!Owned(dir)) return;
        Validate(dir);
        File.Copy(Path.Combine(dir, Original), Path.Combine(dir, Dll), true);
        File.Delete(Path.Combine(dir, Record));
        File.Delete(Path.Combine(dir, Original));
    }
    // Read the PE export table without loading or executing the selected library.
    internal static bool Supports(string path) {
        try {
            using (var reader = new BinaryReader(File.OpenRead(path))) {
                if (reader.ReadUInt16() != 0x5a4d) return false;
                reader.BaseStream.Position = 0x3c;
                uint pe = reader.ReadUInt32();
                reader.BaseStream.Position = pe;
                if (reader.ReadUInt32() != 0x4550 || reader.ReadUInt16() != 0x8664) return false;
                int sections = reader.ReadUInt16();
                reader.BaseStream.Position = pe + 20;
                int optionalSize = reader.ReadUInt16();
                reader.BaseStream.Position = pe + 24;
                if (reader.ReadUInt16() != 0x20b) return false;
                reader.BaseStream.Position = pe + 24 + 112;
                uint exports = reader.ReadUInt32();
                if (exports == 0) return false;
                var rvas = new uint[sections]; var sizes = new uint[sections]; var offsets = new uint[sections];
                for (int i = 0; i < sections; i++) {
                    reader.BaseStream.Position = pe + 24 + optionalSize + i * 40 + 8;
                    uint virtualSize = reader.ReadUInt32(); rvas[i] = reader.ReadUInt32();
                    sizes[i] = Math.Max(virtualSize, reader.ReadUInt32()); offsets[i] = reader.ReadUInt32();
                }
                Func<uint,long> offset = rva => {
                    for (int i = 0; i < sections; i++) if (rva >= rvas[i] && (ulong)rva < (ulong)rvas[i] + sizes[i]) return (long)offsets[i] + rva - rvas[i];
                    throw new IOException("Invalid media export table");
                };
                reader.BaseStream.Position = offset(exports) + 20;
                uint functions = reader.ReadUInt32(), count = reader.ReadUInt32();
                reader.ReadUInt32(); uint names = reader.ReadUInt32();
                // The supported Discord media ABI has exactly one named export.
                if (functions != 1 || count != 1) return false;
                reader.BaseStream.Position = offset(names);
                uint name = reader.ReadUInt32(); reader.BaseStream.Position = offset(name);
                byte[] expected = System.Text.Encoding.ASCII.GetBytes("dme_get_interface\0");
                return reader.ReadBytes(expected.Length).SequenceEqual(expected);
            }
        } catch (IOException) { return false; } catch (ArgumentException) { return false; } catch (OverflowException) { return false; }
    }
}
