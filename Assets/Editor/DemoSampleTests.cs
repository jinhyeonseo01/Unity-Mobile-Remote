using System.IO;
using System.Linq;
using NUnit.Framework;

/// <summary>The demo is here to work on and in the package's samples to install. Both must stay the same.</summary>
sealed class DemoSampleTests
{
    const string k_Project = "Assets/RemoteDemo";
    const string k_Package = "Packages/com.clerin.unity.remotecontrol/Samples~/RemoteDemo";

    [Test]
    public void PackageSampleIsTheSameAsTheProjectDemo()
    {
        var files = Names(k_Project);
        CollectionAssert.IsNotEmpty(files);
        CollectionAssert.AreEqual(files, Names(k_Package), "The two folders hold different files.");
        foreach (var file in files)
            Assert.AreEqual(Text(k_Project, file), Text(k_Package, file), $"{file} differs. Copy it from {k_Project} to {k_Package}.");
    }

    static string[] Names(string folder) => Directory.GetFiles(folder).Select(Path.GetFileName).OrderBy(name => name, System.StringComparer.Ordinal).ToArray();

    // Git may change the line endings of one copy
    static string Text(string folder, string file) => File.ReadAllText(Path.Combine(folder, file)).Replace("\r\n", "\n");
}
