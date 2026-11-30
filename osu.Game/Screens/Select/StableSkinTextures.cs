// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Graphics.Textures;
using osu.Game.Skinning;

namespace osu.Game.Screens.Select
{
    /// <summary>
    /// oily (ilo, 2026-11-30): picture lookups for the Stable "Menu UI", in stable's order: the player's own skin first,
    /// then osu!stable's default skin (read from the stable install, see <see cref="StableDefaultSkinTextures"/>), then lazer's built-in skins.
    /// </summary>
    public static class StableSkinTextures
    {
        public static Texture? Get(ISkinSource skin, StableDefaultSkinTextures? stableDefaults, string name)
        {
            var provider = skin.FindProvider(s => s.GetTexture(name) != null);

            if (provider != null && !isBuiltIn(provider))
                return provider.GetTexture(name);

            return stableDefaults?.GetSkinTexture(name) ?? provider?.GetTexture(name);
        }

        private static bool isBuiltIn(ISkin skin) => skin is DefaultLegacySkin or TrianglesSkin or ArgonSkin;
    }
}
