using System;
using System.Collections.Generic;
using System.Linq;
using RiseOn.Utils;
using Sirenix.OdinInspector;
using UnityEngine;
using RiseOn.Bootstrapper;

namespace RiseOn.Iap {
    public enum IapProductType {
        Consumable
      , [InspectorName("Non-Consumable")] NonConsumable
      , Subscription
    }

    /// <summary>
    /// The project's store catalog, edited in Project Settings > RiseOn > IAP and kept in a Resources asset.
    /// </summary>
    internal sealed class IapSettings : ScriptableObject {
        private static IapSettings current;
        internal static IapSettings Current => current ? current : current = Load();
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetCache() { current = null; }

        [SerializeField, HideInInspector]
        internal BootStepSettings boot = CreateBoot();
        private static BootStepSettings CreateBoot() {
            var result = new BootStepSettings { Background = true };
            result.Stages.Add(new("Connect", "Connecting store"));
            return result;
        }

        public const string ResourceName = "RiseOnIapSettings";

        [Serializable]
        public struct Entry {
            [SerializeField]
            [Tooltip("The product's value in IapProductId: random, so products two branches add do not meet on one number, and kept, so serialized fields keep their product when others are renamed or removed.")]
            internal int number;

            [SerializeField]
            internal string id;

            [SerializeField]
            internal IapProductType type;

            // What the pack's fake store returns for the product; the stores return their own.
            [SerializeField]
            internal string title;

            [SerializeField]
            internal string description;

            [SerializeField]
            internal float price;

            // A consumable's; the page shows it only for those. AllowGenerics for the RiseOn type picker in place of Odin's.
            [SerializeReference, AllowGenerics]
            internal IIapGranter granter;

            public Entry(int number, string id, IapProductType type, float price) {
                this.number = number;
                this.id     = id;
                this.type   = type;
                this.price  = price;
                title       = "";
                description = "";
                granter     = null;
            }

            public int Number => number;
            public string Id => id?.Trim() ?? "";
            public IapProductType Type => type;

            /// <summary>The fake store's title; the id when empty.</summary>
            public string Title => string.IsNullOrWhiteSpace(title) ? Id : title.Trim();

            public string Description => description?.Trim() ?? "";

            /// <summary>The fake store's price in US dollars.</summary>
            public decimal Price => Math.Round((decimal) Mathf.Max(0, price), 2);

            /// <summary>What gives a consumable's content; null for other types, which the store keeps.</summary>
            public IIapGranter Granter => type is IapProductType.Consumable ? granter : null;
        }

        // The sections that stay open come before those that fold.
        [SerializeField, SectionGroup("Stores")]
        [Tooltip("Put before every product id on the App Store, where ids are unique across a team's apps. Empty when the App Store ids are the catalog's.")]
        internal string applePrefix;

        [SerializeField, SectionGroup("Stores"), LabelText("Google Play Key")]
        [Tooltip("Play Console > Monetize with Play > Monetization setup > Licensing: the base64 public key that checks the signature of every purchase.")]
        internal string googlePlayKey;

        [SerializeField, SectionGroup("Stores")]
        [Tooltip("Builds buy from the pack's fake store while ticked, for testing before the products exist on the stores: it returns what each product's Fake Store "
               + "holds, and a sheet asks how each purchase ends. It charges nothing and checks no receipt. The Editor always buys from it, ticked or not.")]
        internal bool fakeStore;

        [SerializeField, SectionGroup("Stores"), LabelText("Fake Store Order")]
        [Tooltip("The fake store panel's sorting order. The project convention defaults to 32000, in the native simulation band; change it to fit the game's panels and canvases.")]
        internal int fakeStoreSortingOrder = 32000;

        [SerializeField, SectionList(Item = "product", Foldable = true, New = nameof(NewEntry))]
        [Tooltip("Ids as in the Play Console; on the App Store each gets the Apple prefix. Code names them as IapProductId members: no_ads is IapProductId.NoAds. "
               + "A consumable takes a Granter, the game's class that gives its content; the arrow before the id opens it, with what the fake store returns.")]
        internal List<Entry> products = new();

        public IReadOnlyList<Entry> Products => products;

        /// <summary>Put before every id on the App Store, where product ids are unique across a team's apps.</summary>
        public string ApplePrefix => applePrefix?.Trim() ?? "";

        /// <summary>Google Play Console > Monetization setup > Licensing, base64.</summary>
        public string GooglePlayKey => googlePlayKey?.Trim() ?? "";

        /// <summary>Builds buy from the pack's fake store, which charges nothing; the Editor always does.</summary>
        public bool FakeStore => fakeStore;

        /// <summary>The id the running store knows the product by.</summary>
        public string StoreId(string id) {
            return Application.platform switch {
            RuntimePlatform.IPhonePlayer  => ApplePrefix + id
          , RuntimePlatform.Android       => id
          , RuntimePlatform.WindowsEditor => id
          , RuntimePlatform.OSXEditor     => id
          , RuntimePlatform.LinuxEditor   => id
          , RuntimePlatform.WindowsPlayer => id
          , RuntimePlatform.OSXPlayer     => id
          , RuntimePlatform.LinuxPlayer   => id
          , RuntimePlatform.WebGLPlayer   => id
          , _                             => throw new ArgumentOutOfRangeException(nameof(Application.platform), Application.platform, "IAP does not support this platform")
            };
        }

        /// <summary>
        /// A random positive number no product has.<br/>
        /// Random, as Localization's DistributedUIDGenerator keeps key ids apart across machines, so products that two branches add do not meet on one number; 31 bits, as Unity serializes enums of 32 bits or smaller.
        /// </summary>
        internal int NewNumber() {
            while (true) {
                var number = BitConverter.ToInt32(Guid.NewGuid().ToByteArray(), 0) & int.MaxValue;
                if (number > 0 && products.All(entry => entry.Number != number)) return number;
            }
        }

#if UNITY_EDITOR
        /// <summary>The catalog itself, for the Editor's Revert.</summary>
        internal List<Entry> EditableProducts => products;
#endif

        // The product the page's + adds; the attribute names this method in player compilation too.
        private Entry NewEntry() {
            return new Entry(NewNumber(), "", IapProductType.Consumable, 0.99f);
        }

        /// <summary>The project's asset, or an empty catalog when the project never saved one.</summary>
        public static IapSettings Load() {
            var asset = Resources.Load<IapSettings>(ResourceName);
            return asset ? asset : CreateInstance<IapSettings>();
        }
    }
}