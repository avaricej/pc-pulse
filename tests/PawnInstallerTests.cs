using System;
using System.IO;

namespace Pulse
{
    internal static class PawnInstallerTests
    {
        // Optional local integrity check only. Neither this nor Run calls Install.
        internal static void VerifyLocal(string path)
        {
            using (var file = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                PawnInstaller.Verify(file);
            Console.WriteLine("PASS PawnIO 2.2.0 file hash and Windows signature, no execution");
        }

        internal static void VerifyDownload()
        {
            // Explicit developer check only. This byte stream is never executed.
            using (var file = new FileStream(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,
                "check-" + Guid.NewGuid().ToString("N") + ".bin"), FileMode.CreateNew, FileAccess.ReadWrite,
                FileShare.Read, 8192, FileOptions.DeleteOnClose))
            {
                PawnInstaller.Download(file);
                file.Flush();
                file.Position = 0;
                PawnInstaller.Verify(file);
            }
            Console.WriteLine("PASS official download, release size, SHA-256 and Authenticode, no execution");
        }

        static void Reject<T>(Action check) where T : Exception
        {
            try { check(); }
            catch (T) { return; }
            throw new Exception("PawnIO validation accepted an invalid input");
        }

        internal static void Run()
        {
            PawnInstaller.RequireMissing("driver_missing");
            foreach (string status in new[] { null, "active", "no_data", "unsupported", "access_denied" })
                Reject<InvalidOperationException>(() => PawnInstaller.RequireMissing(status));
            if (!PawnInstaller.IsReleaseAsset(new Uri("https://release-assets.githubusercontent.com/path")))
                throw new Exception("Missing GitHub asset host");
            foreach (string url in new[] { "http://release-assets.githubusercontent.com/data",
                "https://release-assets.githubusercontent.com.example.org/",
                "https://example.org@objects.githubusercontent.com/",
                "https://objects.githubusercontent.com:9000/" })
                if (PawnInstaller.IsReleaseAsset(new Uri(url))) throw new Exception("Unexpected release redirect");

            byte[] invalid = new byte[PawnInstaller.Size + 1];
            foreach (int length in new[] { 0, PawnInstaller.Size - 1, PawnInstaller.Size + 1 })
                using (var input = new MemoryStream(invalid, 0, length, false))
                    Reject<InvalidDataException>(() => PawnInstaller.CopyPayload(input, Stream.Null));
            using (var input = new MemoryStream(invalid, 0, PawnInstaller.Size, false))
            {
                PawnInstaller.CopyPayload(input, Stream.Null);
                input.Position = 0;
                Reject<InvalidDataException>(() => PawnInstaller.VerifyHash(input));
            }
            PawnInstaller.RequireTrusted(0);
            Reject<InvalidDataException>(() => PawnInstaller.RequireTrusted(1));
            Reject<InvalidDataException>(() => PawnInstaller.RequireTrusted(unchecked((int)0x800B0100)));
            Console.WriteLine("PASS PawnIO setup guards, redirects, size, hash and trust result, offline");
        }
    }
}
