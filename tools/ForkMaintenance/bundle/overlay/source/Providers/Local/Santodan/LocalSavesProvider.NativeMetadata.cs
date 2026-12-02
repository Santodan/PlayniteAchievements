using Playnite.SDK;

namespace PlayniteAchievements.Providers.Local
{
    public partial class LocalSavesProvider
    {
        // Runs before the first Local provider is created, which is after the settings migration.
        static LocalSavesProvider()
        {
            if (!NativeSourceMetadata.RegisterLocalAsExophasePlatform())
            {
                LogManager.GetLogger().Warn("[Santodan] Native sources: upstream's Exophase platform sets could not be extended; native games take no Exophase icons or rarity.");
            }
        }
    }
}
