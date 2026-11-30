// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Resources;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Graphics.Rendering;
using osu.Framework.Graphics.Textures;
using osu.Framework.IO.Stores;
using osu.Framework.Logging;
using osu.Framework.Platform;

namespace osu.Game.Skinning
{
    /// <summary>
    /// oily (ilo, 2026-11-30): osu!stable's own default skin pictures, read from the player's osu!stable install
    /// (they live inside its osu!ui.dll and osu!gameplay.dll). The Stable "Menu UI" uses them for anything the player's skin
    /// leaves out, the way stable falls back to its default skin. Nothing is copied into o!ily; without a stable install this is empty.
    /// </summary>
    public class StableDefaultSkinTextures : TextureStore
    {
        public StableDefaultSkinTextures(IRenderer renderer, GameHost host, Func<string?> stablePath)
            : base(renderer, host.CreateTextureLoaderStore(new StableDefaultSkinStore(stablePath)), scaleAdjust: 1)
        {
        }

        /// <summary>
        /// Like a skin's lookup: the @2x picture at half size if there is one, otherwise the normal one.
        /// </summary>
        public Texture? GetSkinTexture(string name)
        {
            name = name.Replace(@"@2x", string.Empty);

            var texture = Get($"{name}@2x");

            if (texture != null)
            {
                texture.ScaleAdjust = 2;
                return texture;
            }

            texture = Get(name);
            texture?.ScaleAdjust = 1;
            return texture;
        }
    }

    /// <summary>
    /// Reads pictures out of the .resources files embedded in osu!stable's osu!ui.dll and osu!gameplay.dll, without loading those assemblies.
    /// </summary>
    public class StableDefaultSkinStore : IResourceStore<byte[]>
    {
        private static readonly string[] files = { @"osu!ui.dll", @"osu!gameplay.dll" };

        private static readonly byte[] png_header = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };

        private readonly Func<string?> stablePath;

        private readonly Lazy<Dictionary<string, string>> index;

        public StableDefaultSkinStore(Func<string?> stablePath)
        {
            this.stablePath = stablePath;
            index = new Lazy<Dictionary<string, string>>(buildIndex, LazyThreadSafetyMode.ExecutionAndPublication);
        }

        /// <summary>
        /// Every picture name, and the file it's in.
        /// </summary>
        private Dictionary<string, string> buildIndex()
        {
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            try
            {
                string? root = stablePath();

                if (string.IsNullOrEmpty(root))
                    return result;

                foreach (string file in files)
                {
                    string path = Path.Combine(root, file);

                    if (!File.Exists(path))
                        continue;

                    foreach (var reader in openResources(path))
                    {
                        using (reader)
                        {
                            var e = reader.GetEnumerator();

                            while (e.MoveNext())
                            {
                                if (e.Key is string key)
                                    result.TryAdd(key, path);
                            }
                        }
                    }
                }

                Logger.Log($@"Found {result.Count} osu!stable default skin resources in {root}");
            }
            catch (Exception ex)
            {
                Logger.Error(ex, @"Couldn't read osu!stable's default skin");
            }

            return result;
        }

        /// <summary>
        /// The embedded .resources files of a .NET assembly.
        /// </summary>
        private static IEnumerable<ResourceReader> openResources(string path)
        {
            byte[] dll = File.ReadAllBytes(path);
            var found = new List<ResourceReader>();

            using (var pe = new PEReader(new MemoryStream(dll)))
            {
                var corHeader = pe.PEHeaders.CorHeader;

                if (corHeader == null || !pe.HasMetadata)
                    return found;

                var metadata = pe.GetMetadataReader();
                var directory = pe.GetSectionData(corHeader.ResourcesDirectory.RelativeVirtualAddress);

                foreach (var handle in metadata.ManifestResources)
                {
                    var resource = metadata.GetManifestResource(handle);

                    // Only resources stored in this file.
                    if (!resource.Implementation.IsNil)
                        continue;

                    if (!metadata.GetString(resource.Name).EndsWith(@".resources", StringComparison.Ordinal))
                        continue;

                    var blob = directory.GetReader((int)resource.Offset, directory.Length - (int)resource.Offset);
                    int length = blob.ReadInt32();
                    byte[] bytes = blob.ReadBytes(length);

                    found.Add(new ResourceReader(new MemoryStream(bytes)));
                }
            }

            return found;
        }

        public byte[]? Get(string name)
        {
            // Lookups may come with a file extension; stable's names have none.
            if (!index.Value.TryGetValue(name, out string? path))
            {
                name = Path.ChangeExtension(name, null);

                if (!index.Value.TryGetValue(name, out path))
                    return null;
            }

            try
            {
                foreach (var reader in openResources(path))
                {
                    using (reader)
                    {
                        try
                        {
                            reader.GetResourceData(name, out _, out byte[] data);
                            return ExtractImage(data);
                        }
                        catch (ArgumentException)
                        {
                            // Not in this one.
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.Error(ex, $@"Couldn't read ""{name}"" from osu!stable's default skin");
            }

            return null;
        }

        /// <summary>
        /// Stable's pictures are stored as serialized bitmaps or byte arrays, with the PNG file inside. This finds the PNG.
        /// </summary>
        public static byte[]? ExtractImage(byte[] data)
        {
            int start = data.AsSpan().IndexOf(png_header);

            if (start < 0)
                return null;

            ReadOnlySpan<byte> iend = "IEND"u8;
            int end = data.AsSpan(start).IndexOf(iend);

            // The IEND chunk name is followed by its 4 byte checksum.
            return end < 0 ? data[start..] : data[start..(start + end + iend.Length + 4)];
        }

        public Task<byte[]?> GetAsync(string name, CancellationToken cancellationToken = default) => Task.Run(() => Get(name), cancellationToken);

        public Stream? GetStream(string name)
        {
            byte[]? data = Get(name);
            return data == null ? null : new MemoryStream(data);
        }

        public IEnumerable<string> GetAvailableResources() => index.Value.Keys.ToArray();

        public void Dispose()
        {
        }
    }
}
