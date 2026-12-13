using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using OpenUtau.Api;
using OpenUtau.Core;
using OpenUtau.Plugin.JaToZh;
using Xunit;

namespace OpenUtau.Plugin.ZhPhonemizers.Tests {
    static class ZhTestSetup {
        /// <summary>Voicebank files are read as Shift-JIS / GBK, as in OpenUtau (the plugin's own test project did this too).</summary>
        [System.Runtime.CompilerServices.ModuleInitializer]
        internal static void Init() => System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
    }

    public class BuiltInTest {
        static Assembly Builtin => typeof(JaToZhPhonemizer).Assembly;

        /// <summary>Both are in OpenUtau.Plugin.Builtin, with the class names the plugin DLL had, so projects saved
        /// with the DLL (they store the full class name) still find them.</summary>
        [Fact]
        public void BothAreBuiltInWithTheirOldNames() {
            Assert.Equal("OpenUtau.Plugin.Builtin", Builtin.GetName().Name);
            var found = DocManager.NewPhonemizerTypes(Builtin, new HashSet<string>())
                .Where(t => t.FullName!.Contains("ToZh"))
                .Select(t => $"{t.FullName} {t.GetCustomAttribute<PhonemizerAttribute>()!.Tag}")
                .OrderBy(s => s).ToArray();
            Assert.Equal(new[] {
                "OpenUtau.Plugin.JaToZh.JaToZhPhonemizer JA to ZH",
                "OpenUtau.Plugin.ZhPhonemizers.EnToZhPhonemizer EN to ZH",
            }, found);
        }

        /// <summary>An old ZH plugin DLL still in the Plugins folder adds nothing: they are not listed twice.</summary>
        [Fact]
        public void AnOldPluginDllIsNotListedTwice() {
            var known = new HashSet<string>();
            Assert.NotEmpty(DocManager.NewPhonemizerTypes(Builtin, known));
            Assert.Empty(DocManager.NewPhonemizerTypes(Builtin, known));
            // The DLL itself, if the separate project's build is there.
            // Tests run in <source>/OpenUtau.Test/bin/Debug/net10.0-windows; the project sits next to <source>.
            var source = Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(
                Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory)))))!;
            var dll = Path.Combine(Path.GetDirectoryName(source)!, "openutau-zh-phonemizers", "dist", "ZhPhonemizers",
                "OpenUtau.Plugin.ZhPhonemizers.dll");
            Assert.SkipUnless(File.Exists(dll), $"{dll} not found");
            // The DLL was built against a release OpenUtau.Core; the test build's Core has a lower version number.
            ResolveEventHandler core = (_, args) => new AssemblyName(args.Name).Name == "OpenUtau.Core" ? typeof(DocManager).Assembly : null;
            AppDomain.CurrentDomain.AssemblyResolve += core;
            Assembly old;
            try {
                old = Assembly.LoadFile(dll);
                old.GetExportedTypes();
            } finally {
                AppDomain.CurrentDomain.AssemblyResolve -= core;
            }
            Assert.Equal(2, old.GetExportedTypes().Count(t => !t.IsAbstract && t.IsSubclassOf(typeof(Phonemizer))));
            Assert.Empty(DocManager.NewPhonemizerTypes(old, known));
        }
    }
}
