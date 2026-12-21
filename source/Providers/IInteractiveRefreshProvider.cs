using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Playnite.SDK.Models;
using PlayniteAchievements.Models;
using PlayniteAchievements.Models.Achievements;

namespace PlayniteAchievements.Providers
{
    internal interface IInteractiveRefreshProvider
    {
        Task<RebuildPayload> RefreshInteractivelyAsync(
            IReadOnlyList<Game> games,
            Action<Game> onGameStarting,
            Func<Game, GameAchievementData, Task> onGameCompleted,
            CancellationToken cancel);
    }
}
