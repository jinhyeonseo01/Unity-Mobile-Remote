using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Compilation;

namespace Clerin.UnityRemote.Tests
{
    /// <summary>The package is for the editor: a game's build must not contain any of it.</summary>
    sealed class BuildTests
    {
        const string k_Package = "Packages/com.clerin.unity.remotecontrol/";

        [Test]
        public void BuildsContainNoCodeOfThePackage()
        {
            var files = CompilationPipeline.GetAssemblies(AssembliesType.Player).SelectMany(a => a.sourceFiles).ToArray();
            Assert.That(files, Is.Not.Empty);
            Assert.That(files.Where(f => f.Replace('\\', '/').Contains(k_Package)), Is.Empty);
        }

        [Test]
        public void BuildsContainNoLibraryOfThePackage()
        {
            var plugins = PluginImporter.GetAllImporters().Where(p => p.assetPath.StartsWith(k_Package)).ToArray();
            Assert.That(plugins, Is.Not.Empty);
            foreach (var plugin in plugins)
            {
                Assert.That(plugin.GetCompatibleWithAnyPlatform(), Is.False, plugin.assetPath);
                foreach (var target in new[] { BuildTarget.Android, BuildTarget.iOS, BuildTarget.StandaloneWindows64, BuildTarget.StandaloneOSX, BuildTarget.StandaloneLinux64, BuildTarget.WebGL })
                    Assert.That(plugin.GetCompatibleWithPlatform(target), Is.False, $"{plugin.assetPath} on {target}");
            }
        }
    }
}
