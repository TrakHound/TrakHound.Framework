// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.IO.Compression;
using System.Text;
using TrakHound.Packages;

namespace TrakHound.Common.Tests
{
    /// <summary>
    /// Reading a Package's Readme from the Package file, as a Package Server does
    /// </summary>
    public class PackageReadMeTests
    {
        private static byte[] CreateArchive(params (string Name, byte[] Contents)[] entries)
        {
            using (var output = new MemoryStream())
            {
                using (var archive = new ZipArchive(output, ZipArchiveMode.Create, true))
                {
                    foreach (var entry in entries)
                    {
                        using (var stream = archive.CreateEntry(entry.Name).Open()) stream.Write(entry.Contents);
                    }
                }

                return output.ToArray();
            }
        }

        private static (string, byte[]) Text(string name, string text) => (name, Encoding.UTF8.GetBytes(text));

        private static TrakHoundPackageReadMeJson Read(byte[] archive)
        {
            using (var stream = new MemoryStream(archive)) return TrakHoundPackageReadMeJson.ReadFromArchive(stream, "uuid");
        }


        [Fact]
        public void Markdown_IsPreferredOverText()
        {
            var result = Read(CreateArchive(Text("Readme.txt", "text"), Text("Readme.md", "# Markdown"), Text("module.dll", "module")));

            Assert.Equal("uuid", result.Uuid);
            Assert.Equal("Readme.md", result.Filename);
            Assert.Equal("# Markdown", result.Content);
            Assert.Null(result.Error);
        }

        [Fact]
        public void Text_IsReadWhenThereIsNoMarkdown()
        {
            var result = Read(CreateArchive(Text("Readme.txt", "text")));

            Assert.Equal("Readme.txt", result.Filename);
            Assert.Equal("text", result.Content);
        }

        [Fact]
        public void Filename_IsMatchedInAnyCase()
        {
            Assert.Equal("# Upper", Read(CreateArchive(Text("README.md", "# Upper"))).Content);
        }

        [Fact]
        public void OnlyTheRootReadme_IsRead()
        {
            var result = Read(CreateArchive(Text("docs/Readme.md", "# Nested")));

            Assert.Null(result.Filename);
            Assert.Null(result.Content);
            Assert.Null(result.Error);
        }

        [Fact]
        public void Bom_IsNotPartOfTheContent()
        {
            var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes("# Title")).ToArray();

            Assert.Equal("# Title", Read(CreateArchive(("Readme.md", bytes))).Content);
        }

        [Fact]
        public void LargeReadme_IsLeftOutWithAnError()
        {
            var result = Read(CreateArchive(("Readme.md", new byte[TrakHoundPackageReadMeJson.MaxSize + 1])));

            Assert.Null(result.Content);
            Assert.NotNull(result.Error);
        }

        [Fact]
        public void BuiltPackage_IncludesTheReadme()
        {
            var directory = Path.Combine(Path.GetTempPath(), $"trakhound-readme-{Guid.NewGuid():N}");
            try
            {
                Directory.CreateDirectory(Path.Combine(directory, "dist"));
                File.WriteAllText(Path.Combine(directory, "dist", "module.dll"), "module");
                File.WriteAllText(Path.Combine(directory, "Readme.md"), "# Test.Function");

                var packageBytes = new TrakHoundPackageBuilder { Category = "function", Id = "Test.Function", Version = "1.0.0" }.Build().Package(directory);

                Assert.Equal("# Test.Function", Read(packageBytes).Content);
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }
    }
}
