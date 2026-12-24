using System;
using System.Collections.Generic;
using UnityEngine;

namespace RiseOn.Iap {
    /// <summary>What the player's account owns on the fake store. The Editor keeps it between Play sessions, as the stores do; a build forgets it when it closes.<br/>
    /// Players end a subscription or get a refund in the store, outside the game. In the Editor the IAP settings page stands in for that.</summary>
    internal static class IapFakeAccount {
        private const string Key = "RiseOn.Iap.FakeAccount";

        private static HashSet<string> owned;

        /// <summary>The account lost a product. Only the App Store tells a running game; with Google Play it learns at the next launch or restore.</summary>
        internal static event Action<string> Lost;

        /// <summary>Ids as the fake store knows them.</summary>
        internal static IReadOnlyCollection<string> Owned => owned ??= Load();

        internal static bool Owns(string id) => ((HashSet<string>) Owned).Contains(id);

        internal static void Set(string id, bool owns) {
            var ids = (HashSet<string>) Owned;
            if (!(owns ? ids.Add(id) : ids.Remove(id))) return;
            if (Application.isEditor) {
                PlayerPrefs.SetString(Key, string.Join("\n", ids));
                PlayerPrefs.Save();
            }
            if (!owns) Lost?.Invoke(id);
        }

        private static HashSet<string> Load() => new(Application.isEditor ? PlayerPrefs.GetString(Key).Split('\n', StringSplitOptions.RemoveEmptyEntries) : Array.Empty<string>());
    }
}