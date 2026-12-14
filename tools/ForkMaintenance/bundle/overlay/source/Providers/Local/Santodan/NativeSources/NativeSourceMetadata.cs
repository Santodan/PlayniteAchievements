using System.Collections.Generic;
using PlayniteAchievements.Models.Achievements;
using PlayniteAchievements.Models.Settings;

namespace PlayniteAchievements.Providers.Local
{
    /// <summary>
    /// Lets the metadata sources serve native-source games without changing upstream code. A native
    /// game's payload names the Exophase platform of its achievements (<see cref="MetadataHints.PlatformSlug"/>),
    /// which upstream's own-platform Exophase source reads before the servicing provider. "Local" joins
    /// the platforms that may take Exophase rarity and default to Exophase icons; every other Local
    /// game carries no platform, so that lookup ends at once and is recorded as no match.
    /// </summary>
    internal static class NativeSourceMetadata
    {
        internal const string LocalProviderKey = "Local";

        private static readonly object Sync = new object();
        private static bool _registered;

        /// <summary>
        /// The Exophase platform slug of a native source's achievements, or null for a source with
        /// no console list on Exophase (PC ports, community patches, Nintendo ports, GFWL) or one
        /// that already bundles its icons and rarity (Project Dream).
        /// </summary>
        internal static string ExophasePlatform(string source)
        {
            switch (source)
            {
                case "ps3recomp": return "ps3";
                case "ps4recomp": case "sanctuary": case "issn": case "issnfl": case "deadnation": return "ps4";
                case "kytyps5": return "ps5";
                case "x360recomp": case "fh2azimuth": case "cogbox": return "xbox-360";
                default: return null;
            }
        }

        /// <summary>The hints a native payload carries, or null when the source has no Exophase platform.</summary>
        internal static MetadataHints Hints(string source)
        {
            var platform = ExophasePlatform(source);
            return platform == null ? null : new MetadataHints { PlatformSlug = platform };
        }

        /// <summary>
        /// Adds "Local" to upstream's Exophase rarity and icon platform sets, once. Must run after the
        /// settings migration (it seeds rarity per platform in those sets); the Local provider's type
        /// initializer runs when the providers are created, which is after settings load.
        /// Returns false when the sets cannot be extended (an upstream change to their type).
        /// </summary>
        internal static bool RegisterLocalAsExophasePlatform()
        {
            lock (Sync)
            {
                if (_registered)
                {
                    return true;
                }

                var rarity = MetadataChoices.ExophaseRarityProviders as ICollection<string>;
                var icons = MetadataChoices.ExophaseIconProviders as ICollection<string>;
                if (rarity == null || rarity.IsReadOnly || icons == null || icons.IsReadOnly)
                {
                    return false;
                }

                if (!rarity.Contains(LocalProviderKey)) rarity.Add(LocalProviderKey);
                if (!icons.Contains(LocalProviderKey)) icons.Add(LocalProviderKey);
                _registered = true;
                return true;
            }
        }
    }
}
