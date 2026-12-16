using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;

[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]

namespace Pulse
{
    // Called on a worker only after explicit consent in the sensor dialog.
    internal static class PawnInstaller
    {
        const string Url = "https://github.com/namazso/PawnIO.Setup/releases/download/2.2.0/PawnIO_setup.exe";
        // https://github.com/namazso/PawnIO.Setup/releases/expanded_assets/2.2.0
        const string Digest = "1F519A22E47187F70A1379A48CA604981C4FCF694F4E65B734AAA74A9FBA3032";
        internal const int Size = 3410960;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool CreateDirectory(string path, IntPtr attributes);

        internal static void RequireMissing(string status)
        {
            if (status != "driver_missing")
                throw new InvalidOperationException("Установка отменена. PawnIO уже обнаружен или недоступен для этой системы.");
        }

        public static int Install(Func<bool> cancelled)
        {
            if (cancelled()) throw new OperationCanceledException();
            RequireMissing(CpuMonitor.DriverStatus());
            string root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrEmpty(root) || root.StartsWith(@"\\", StringComparison.Ordinal) ||
                new DriveInfo(Path.GetPathRoot(root)).DriveType != DriveType.Fixed)
                throw new IOException("Нет локальной папки для установки PawnIO.");
            for (var d = new DirectoryInfo(root); d != null; d = d.Parent)
                if ((d.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Для установки нужна локальная папка без перенаправлений.");

            string folder = Path.Combine(root, "PCPulse-Setup-" + Guid.NewGuid().ToString("N"));
            string path = Path.Combine(folder, "PawnIO_setup.exe");
            // Atomic creation, never reuse an existing directory or file.
            if (!CreateDirectory(folder, IntPtr.Zero))
                throw new IOException("Не удалось создать временную папку для PawnIO.");
            bool created = false;
            try
            {
                using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    created = true;
                    Download(output);
                }
                // Neither writing nor replacing the verified EXE is allowed until setup exits.
                using (var file = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    Verify(file);
                    RequireMissing(CpuMonitor.DriverStatus());
                    if (cancelled()) throw new OperationCanceledException();
                    var start = new ProcessStartInfo(path, "-install -silent")
                    {
                        UseShellExecute = true, Verb = "runas", WorkingDirectory = Environment.SystemDirectory
                    };
                    using (var process = Process.Start(start))
                    {
                        if (process == null) throw new InvalidOperationException("Не удалось запустить установщик PawnIO.");
                        process.WaitForExit();
                        return process.ExitCode;
                    }
                }
            }
            catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) { return 1223; }
            catch (WebException ex)
            {
                throw new IOException("Не удалось скачать PawnIO с GitHub. Проверьте подключение к интернету.", ex);
            }
            finally
            {
                try
                {
                    if (created) File.Delete(path);
                    Directory.Delete(folder, false);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        internal static bool IsReleaseAsset(Uri uri) =>
            uri != null && uri.IsAbsoluteUri && uri.Scheme == Uri.UriSchemeHttps && uri.IsDefaultPort &&
            uri.UserInfo.Length == 0 &&
            (uri.Host == "release-assets.githubusercontent.com" || uri.Host == "objects.githubusercontent.com");

        internal static void Download(Stream output)
        {
            // The portable EXE has no app.config. Use Windows TLS defaults.
            ServicePointManager.SecurityProtocol = SecurityProtocolType.SystemDefault;
            var uri = new Uri(Url);
            using (var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(60)))
            for (int hop = 0; hop <= 1; hop++)
            {
                var request = WebRequest.CreateHttp(uri);
                request.AllowAutoRedirect = false;
                request.Timeout = request.ReadWriteTimeout = 20000;
                request.UserAgent = "PCPulse";
                using (deadline.Token.Register(request.Abort))
                using (var response = (HttpWebResponse)request.GetResponse())
                {
                    if (hop == 0 && (response.StatusCode == HttpStatusCode.Found ||
                        response.StatusCode == HttpStatusCode.TemporaryRedirect) &&
                        Uri.TryCreate(response.Headers["Location"], UriKind.Absolute, out var asset) && IsReleaseAsset(asset))
                    {
                        uri = asset;
                        continue;
                    }
                    if (response.StatusCode != HttpStatusCode.OK ||
                        (response.ContentLength != -1 && response.ContentLength != Size))
                        throw new InvalidDataException("GitHub вернул неожиданный ответ. Установка отменена.");
                    using (var input = response.GetResponseStream()) CopyPayload(input, output);
                    return;
                }
            }
            throw new InvalidDataException("Не удалось получить официальный установщик PawnIO.");
        }

        internal static void CopyPayload(Stream input, Stream output)
        {
            byte[] buffer = new byte[65536];
            int count, total = 0;
            while ((count = input.Read(buffer, 0, buffer.Length)) > 0)
            {
                total += count;
                if (total > Size) break;
                output.Write(buffer, 0, count);
            }
            if (total != Size) throw new InvalidDataException("Размер установщика PawnIO не совпадает. Установка отменена.");
        }

        internal static void VerifyHash(Stream input)
        {
            using (var sha = SHA256.Create())
                if (input.Length != Size || BitConverter.ToString(sha.ComputeHash(input)).Replace("-", "") != Digest)
                    throw new InvalidDataException("Контрольная сумма PawnIO не совпадает. Установка отменена.");
        }

        [StructLayout(LayoutKind.Sequential)]
        struct TrustFile
        {
            public uint Size;
            public IntPtr Path, Handle, Subject;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct TrustData
        {
            public uint Size;
            public IntPtr Policy, Client;
            public uint UI, Revocation, Choice;
            public IntPtr File;
            public uint StateAction;
            public IntPtr State, Url;
            public uint Flags, Context;
            public IntPtr Settings;
        }

        [DllImport("wintrust.dll", ExactSpelling = true)]
        static extern int WinVerifyTrust(IntPtr window, ref Guid action, ref TrustData data);

        internal static void RequireTrusted(int result)
        {
            // WinVerifyTrust returns a LONG. Even a positive value means failure.
            if (result != 0)
                throw new InvalidDataException("Windows не подтвердила подпись PawnIO. Установка отменена.");
        }

        // The hash pins the exact signed release. Windows must also trust its Authenticode signature.
        internal static void Verify(FileStream file)
        {
            VerifyHash(file);
            file.Position = 0;
            var action = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE"); // GENERIC_VERIFY_V2
            var info = new TrustFile { Size = (uint)Marshal.SizeOf<TrustFile>() };
            var data = new TrustData
            {
                Size = (uint)Marshal.SizeOf<TrustData>(),
                UI = 2, Choice = 1, Revocation = 1, Flags = 0x80 // UI_NONE, FILE, chain excluding root
            };
            try
            {
                info.Path = Marshal.StringToHGlobalUni(file.Name);
                info.Handle = file.SafeFileHandle.DangerousGetHandle();
                data.File = Marshal.AllocHGlobal((int)info.Size);
                Marshal.StructureToPtr(info, data.File, false);
                RequireTrusted(WinVerifyTrust(new IntPtr(-1), ref action, ref data));
            }
            finally
            {
                Marshal.FreeHGlobal(data.File);
                Marshal.FreeHGlobal(info.Path);
                GC.KeepAlive(file);
            }
        }
    }
}
