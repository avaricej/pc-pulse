using System;
using System.IO;
using System.Reflection;
using System.Collections.Generic;

namespace Pulse
{
    // The CPU provider and its dependencies are kept as separate, unmodified assemblies.
    static class Embedded
    {
        static readonly Assembly Host = typeof(Embedded).Assembly;
        static readonly Dictionary<string, Assembly> Loaded = new Dictionary<string, Assembly>(StringComparer.OrdinalIgnoreCase);
        public static void Initialize() => AppDomain.CurrentDomain.AssemblyResolve += Resolve;

        static Assembly Resolve(object sender, ResolveEventArgs e)
        {
            string name = new AssemblyName(e.Name).Name;
            lock (Loaded)
            {
                Assembly result;
                if (Loaded.TryGetValue(name, out result)) return result;
                using (var source = Host.GetManifestResourceStream("PCPulse.Lib." + name + ".dll"))
                {
                    if (source == null) return null;
                    using (var bytes = new MemoryStream())
                    {
                        source.CopyTo(bytes);
                        result = Assembly.Load(bytes.ToArray());
                    }
                }
                Loaded[name] = result;
                return result;
            }
        }

        public static void SaveNotices(string path)
        {
            using (var src = Host.GetManifestResourceStream("PCPulse.NOTICES"))
            using (var file = new FileStream(path, FileMode.Create, FileAccess.Write))
                src.CopyTo(file);
        }
    }
}
