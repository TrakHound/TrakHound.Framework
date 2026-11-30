// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using System.Text;
using TrakHound.Buffers;
using TrakHound.Logging;

namespace TrakHound.Common.Tests
{
    /// <summary>
    /// An Operation Buffer's File Buffer reports the bytes waiting on disk (RemainingSize), so its backlog can be monitored.
    /// Uses the process-wide Data Directory, so these tests don't run alongside others
    /// </summary>
    [Collection(nameof(DataDirectoryTests))]
    public class OperationBufferRemainingSizeTests : IDisposable
    {
        private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(15);

        private readonly string _dataPath = Path.Combine(Path.GetTempPath(), "trakhound-buffer-remaining-" + Guid.NewGuid().ToString("N"));


        public OperationBufferRemainingSizeTests()
        {
            TrakHoundDataDirectory.Path = _dataPath;
        }

        public void Dispose()
        {
            TrakHoundDataDirectory.Path = null;
            try { Directory.Delete(_dataPath, true); } catch { }
        }


        [Fact]
        public async Task Items_Stored_While_Processing_Fails_Are_Counted_Until_Processed()
        {
            using var buffer = new TestBuffer("remaining-" + Guid.NewGuid().ToString("N"));
            buffer.Fail = true;
            buffer.Start();

            for (var i = 0; i < 20; i++) Assert.True(buffer.Add($"item-{i:000}"));

            // Stored on disk while the Working Queue (limit 1) holds an Item that keeps failing
            await WaitFor(() => buffer.Metrics.FileBuffer.RemainingSize > 0);
            await WaitFor(() => buffer.Metrics.FileBuffer.RemainingSize == GetPageFilesSize(buffer.Id));

            buffer.Fail = false;

            await WaitFor(() => buffer.ProcessedCount == 20);
            await WaitFor(() => buffer.Metrics.FileBuffer.RemainingSize == 0);

            Assert.Equal(0, GetPageFilesSize(buffer.Id));
        }

        [Fact]
        public void Pages_Already_On_Disk_Are_Counted_And_Removed_Pages_Are_Not()
        {
            var id = "remaining-" + Guid.NewGuid().ToString("N");

            using (var setup = CreateFileBuffer(id))
            {
                File.WriteAllBytes(setup.GetPagePath(1000, true), new byte[100]);
                File.WriteAllBytes(setup.GetPagePath(1001, true), new byte[50]);
            }

            using var fileBuffer = CreateFileBuffer(id);
            Assert.Equal(150, fileBuffer.RemainingSize);

            fileBuffer.AddWrittenBytes(25);
            Assert.Equal(175, fileBuffer.RemainingSize);

            fileBuffer.DeletePage(1000);
            Assert.Equal(75, fileBuffer.RemainingSize);

            // Moved to "failed", so no longer waiting to be read
            fileBuffer.QuarantinePage(1001);
            Assert.Equal(25, fileBuffer.RemainingSize);
        }

        [Fact]
        public void Rewriting_A_Page_Updates_The_Size()
        {
            var id = "remaining-" + Guid.NewGuid().ToString("N");

            using var fileBuffer = CreateFileBuffer(id);

            var items = new[] { "first", "second", "third" };
            using (var stream = new FileStream(fileBuffer.GetPagePath(1000, true), FileMode.Create))
            {
                var pageSize = 0;
                fileBuffer.Write(stream, ref pageSize, int.MaxValue, ref items, 0, items.Length, out _);
                fileBuffer.AddWrittenBytes(pageSize);
            }

            // Keep only the last Item (as the Read Buffer does with a partly delivered Page on Stop)
            fileBuffer.RewritePage(1000, items, 2, 1);

            Assert.Equal(new FileInfo(fileBuffer.GetPagePath(1000)).Length, fileBuffer.RemainingSize);
        }


        private static OperationFileBuffer<string> CreateFileBuffer(string id)
        {
            return new OperationFileBuffer<string>(id, Deserialize, Serialize);
        }

        private static long GetPageFilesSize(string bufferId)
        {
            var directory = TrakHoundDataDirectory.GetPath(OperationFileBuffer<string>.DirectoryBuffer, bufferId.ToSnakeCase().ToLower());
            if (!Directory.Exists(directory)) return 0;

            return Directory.GetFiles(directory, "*", SearchOption.TopDirectoryOnly).Sum(o => new FileInfo(o).Length);
        }

        private static async Task WaitFor(Func<bool> condition)
        {
            var stopwatch = System.Diagnostics.Stopwatch.StartNew();
            while (!condition())
            {
                Assert.True(stopwatch.Elapsed < _timeout, "Timed out waiting for the condition");
                await Task.Delay(50);
            }
        }

        private static string Deserialize(ReadOnlyMemory<byte> bytes) => Encoding.UTF8.GetString(bytes.Span);

        private static int Serialize(Stream stream, string item)
        {
            var bytes = Encoding.UTF8.GetBytes(item);
            stream.Write(bytes);
            return bytes.Length;
        }


        private class TestBuffer : TrakHoundOperationBuffer<string>
        {
            private int _processedCount;

            public volatile bool Fail;

            public int ProcessedCount => Volatile.Read(ref _processedCount);


            public TestBuffer(string id) : base(id, "test", new TrakHoundLogger("test"), bufferConfiguration: new TrakHoundBufferConfiguration
            {
                Interval = 10,
                RetryInterval = 10,
                MaxItemsPerInterval = 1,
                QueuedItemLimit = 1,
                FileBufferEnabled = true,
                FileBufferForceEnabled = true,
                FileBufferReadInterval = 10,
                FileBufferWriteInterval = 10
            })
            {
                DeserializeFunction = Deserialize;
                SerializeFunction = Serialize;
                ProcessFunction = items =>
                {
                    if (Fail) return Task.FromResult(false);

                    Interlocked.Add(ref _processedCount, items.Length);
                    return Task.FromResult(true);
                };
            }

            public new void Start() => base.Start();
        }
    }
}
