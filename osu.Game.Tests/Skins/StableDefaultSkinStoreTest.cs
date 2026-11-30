// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using osu.Game.Skinning;

namespace osu.Game.Tests.Skins
{
    [TestFixture]
    public class StableDefaultSkinStoreTest
    {
        [Test]
        public void TestNoStableInstall()
        {
            var store = new StableDefaultSkinStore(() => null);

            Assert.That(store.GetAvailableResources(), Is.Empty);
            Assert.That(store.Get("songselect-top"), Is.Null);
        }

        [Test]
        public void TestReadsEmbeddedResourceNames()
        {
            // Any .NET assembly with embedded .resources files is read the same way as stable's osu!ui.dll.
            string folder = Path.Combine(Path.GetTempPath(), $"oily-stable-{Guid.NewGuid()}");
            Directory.CreateDirectory(folder);

            try
            {
                File.Copy(osu.Game.Resources.OsuResources.ResourceAssembly.Location, Path.Combine(folder, "osu!ui.dll"));

                var store = new StableDefaultSkinStore(() => folder);

                Assert.That(store.GetAvailableResources().Count(), Is.GreaterThan(0));
                Assert.That(store.Get("not-a-real-picture"), Is.Null);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Test]
        public void TestFindsPngInsideSerializedData()
        {
            byte[] png = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, (byte)'I', (byte)'E', (byte)'N', (byte)'D', 9, 9, 9, 9 };
            byte[] data = new byte[] { 0, 1, 2, 3, 4 }.Concat(png).Concat(new byte[] { 7, 7 }).ToArray();

            Assert.That(StableDefaultSkinStore.ExtractImage(data), Is.EqualTo(png));
            Assert.That(StableDefaultSkinStore.ExtractImage(new byte[] { 1, 2, 3 }), Is.Null);
        }
    }
}
