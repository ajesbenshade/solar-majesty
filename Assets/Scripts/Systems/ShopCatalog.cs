using System.Collections.Generic;
using UnityEngine;

namespace SolarMajesty
{
    /// <summary>
    /// Majesty shops (prices in Majesty 2 gold: potions 20, regeneration amulet 300,
    /// blacksmith gear 300–480). Every sale lands in the vendor's till. Guild halls sell class kits. The market sells potions
    /// and the regen necklace. The blacksmith sells guild arms and armor.
    /// The inn is rest only.
    /// The list below is the default. A <see cref="ShopDatabase"/> at
    /// <c>Resources/Data/ShopDatabase</c> overrides it item by item (see Docs/DATA_CATALOGS.md).
    /// </summary>
    public static class ShopCatalog
    {
        private static List<ShopItemDef> _items;

        /// <summary>The live list: the database asset when there is one, else <see cref="DefaultItems"/>.</summary>
        private static List<ShopItemDef> Items
        {
            get
            {
                if (_items != null) return _items;
                var db = CatalogDatabase.Load<ShopDatabase>(ShopDatabase.ResourcePath, out bool settled);
                var resolved = Resolve(db);
                if (settled) _items = resolved;
                return resolved;
            }
        }

        /// <summary>The built-in list, ignoring any database asset.</summary>
        public static IReadOnlyList<ShopItemDef> Defaults => DefaultItems;

        /// <summary>True when a database asset is supplying the shop list.</summary>
        public static bool UsingDatabase { get; private set; }

        /// <summary>Use <paramref name="db"/> from now on; null pins the built-in list.</summary>
        public static void UseDatabase(ShopDatabase db) => _items = Resolve(db);

        /// <summary>Forget the resolved list; the next read loads the Resources asset again.</summary>
        public static void ReloadDatabase()
        {
            _items = null;
            UsingDatabase = false;
        }

        /// <summary>
        /// Phase 6 entry point over the same database: <paramref name="database"/> when given, else the
        /// Resources asset, else (with <paramref name="useAsset"/> false) the built-in list.
        /// </summary>
        public static void Reload(ShopDatabase database = null, bool useAsset = true)
        {
            if (database != null) UseDatabase(database);
            else if (useAsset) ReloadDatabase();
            else UseDatabase(null);
        }

        private static List<ShopItemDef> Resolve(ShopDatabase db)
        {
            UsingDatabase = db != null && db.items != null && db.items.Count > 0;
            if (!UsingDatabase) return DefaultItems;
            return CatalogDatabase.Merge(
                DefaultItems,
                db.ToDefs(DefaultFor),
                d => d.Id,
                id => id != ShopItemId.None,
                "ShopDatabase");
        }

        private static ShopItemDef DefaultFor(ShopItemId id)
        {
            for (int i = 0; i < DefaultItems.Count; i++)
                if (DefaultItems[i].Id == id) return DefaultItems[i];
            return null;
        }

        private static readonly List<ShopItemDef> DefaultItems = new List<ShopItemDef>
        {
            new ShopItemDef
            {
                Id = ShopItemId.HorizonOptics,
                Kind = ShopItemKind.PermanentSuit,
                Vendor = ShopVendor.GuildHall,
                ForClass = SpecialistClass.ScoutDrone,
                DisplayName = "Horizon Optics",
                Description = "Scout visor. Permanent speed.",
                Cost = 150,
                SpeedBonus = 0.18f
            },
            new ShopItemDef
            {
                Id = ShopItemId.AnvilRig,
                Kind = ShopItemKind.PermanentSuit,
                Vendor = ShopVendor.GuildHall,
                ForClass = SpecialistClass.EngineerBot,
                DisplayName = "Anvil Rig",
                Description = "Tool harness. Permanent work rate.",
                Cost = 200,
                WorkBonus = 0.18f,
                ArmorMitigation = 0.08f
            },
            new ShopItemDef
            {
                Id = ShopItemId.AegisShell,
                Kind = ShopItemKind.PermanentSuit,
                Vendor = ShopVendor.GuildHall,
                ForClass = SpecialistClass.DefenseMech,
                DisplayName = "Aegis Shell",
                Description = "Lodge plating. Permanent armor.",
                Cost = 250,
                ArmorMitigation = 0.22f
            },
            new ShopItemDef
            {
                Id = ShopItemId.TriagePack,
                Kind = ShopItemKind.PermanentSuit,
                Vendor = ShopVendor.GuildHall,
                ForClass = SpecialistClass.Medic,
                DisplayName = "Triage Pack",
                Description = "Field kit. Light armor, faster rest heal.",
                Cost = 180,
                ArmorMitigation = 0.10f,
                RegenPerSecond = 0.02f
            },
            new ShopItemDef
            {
                Id = ShopItemId.SuitFieldShell,
                Kind = ShopItemKind.PermanentSuit,
                Vendor = ShopVendor.GuildHall,
                ForClass = SpecialistClass.DefenseMech,
                DisplayName = "Field Shell",
                Description = "Light EVA plating. Permanent armor.",
                Cost = 200,
                ArmorMitigation = 0.18f
            },
            new ShopItemDef
            {
                Id = ShopItemId.SuitHardplate,
                Kind = ShopItemKind.PermanentSuit,
                Vendor = ShopVendor.GuildHall,
                ForClass = SpecialistClass.DefenseMech,
                DisplayName = "Hardplate Suit",
                Description = "Heavy armor. Permanent, slight speed cost.",
                Cost = 400,
                ArmorMitigation = 0.32f,
                SpeedBonus = -0.06f
            },
            new ShopItemDef
            {
                Id = ShopItemId.HealthPotion,
                Kind = ShopItemKind.ConsumablePotion,
                Vendor = ShopVendor.Market,
                DisplayName = "Health Potion",
                Description = "Instant chassis patch.",
                Cost = 20,
                HealAmount = 0.45f
            },
            new ShopItemDef
            {
                Id = ShopItemId.MagicPotion,
                Kind = ShopItemKind.ConsumablePotion,
                Vendor = ShopVendor.Market,
                DisplayName = "Magic Potion",
                Description = "Temporary work and courage.",
                Cost = 40,
                WorkBonus = 0.22f,
                CourageBonus = 0.16f,
                DurationSeconds = 50f
            },
            new ShopItemDef
            {
                Id = ShopItemId.RegenNecklace,
                Kind = ShopItemKind.Accessory,
                Vendor = ShopVendor.Market,
                DisplayName = "Regen Necklace",
                Description = "Slow HP regen while worn.",
                Cost = 300,
                RegenPerSecond = 0.035f
            },
            new ShopItemDef
            {
                Id = ShopItemId.HorizonNeedle,
                Kind = ShopItemKind.Weapon,
                Vendor = ShopVendor.Blacksmith,
                ForClass = SpecialistClass.ScoutDrone,
                DisplayName = "Horizon Needle",
                Description = "Lodge carbine. Permanent damage.",
                Cost = 350,
                DamageBonus = 0.22f,
                SpeedBonus = 0.06f
            },
            new ShopItemDef
            {
                Id = ShopItemId.HorizonWeave,
                Kind = ShopItemKind.PermanentSuit,
                Vendor = ShopVendor.Blacksmith,
                ForClass = SpecialistClass.ScoutDrone,
                DisplayName = "Horizon Weave",
                Description = "Light scout mail.",
                Cost = 300,
                ArmorMitigation = 0.16f,
                SpeedBonus = 0.08f
            },
            new ShopItemDef
            {
                Id = ShopItemId.AnvilSledge,
                Kind = ShopItemKind.Weapon,
                Vendor = ShopVendor.Blacksmith,
                ForClass = SpecialistClass.EngineerBot,
                DisplayName = "Anvil Sledge",
                Description = "Forge hammer. Damage and weld.",
                Cost = 375,
                DamageBonus = 0.18f,
                WorkBonus = 0.12f
            },
            new ShopItemDef
            {
                Id = ShopItemId.AnvilPlate,
                Kind = ShopItemKind.PermanentSuit,
                Vendor = ShopVendor.Blacksmith,
                ForClass = SpecialistClass.EngineerBot,
                DisplayName = "Anvil Plate",
                Description = "Welder plate. Heavy armor.",
                Cost = 400,
                ArmorMitigation = 0.28f,
                SpeedBonus = -0.04f
            },
            new ShopItemDef
            {
                Id = ShopItemId.AegisPike,
                Kind = ShopItemKind.Weapon,
                Vendor = ShopVendor.Blacksmith,
                ForClass = SpecialistClass.DefenseMech,
                DisplayName = "Aegis Pike",
                Description = "Lodge spear. Permanent damage.",
                Cost = 400,
                DamageBonus = 0.28f
            },
            new ShopItemDef
            {
                Id = ShopItemId.AegisMail,
                Kind = ShopItemKind.PermanentSuit,
                Vendor = ShopVendor.Blacksmith,
                ForClass = SpecialistClass.DefenseMech,
                DisplayName = "Aegis Mail",
                Description = "Watchmail. Heaviest lodge armor.",
                Cost = 480,
                ArmorMitigation = 0.38f,
                SpeedBonus = -0.08f
            },
            new ShopItemDef
            {
                Id = ShopItemId.TriageInjector,
                Kind = ShopItemKind.Weapon,
                Vendor = ShopVendor.Blacksmith,
                ForClass = SpecialistClass.Medic,
                DisplayName = "Triage Injector",
                Description = "Field lance. Light damage, extra regen.",
                Cost = 340,
                DamageBonus = 0.10f,
                RegenPerSecond = 0.03f
            },
            new ShopItemDef
            {
                Id = ShopItemId.TriageMail,
                Kind = ShopItemKind.PermanentSuit,
                Vendor = ShopVendor.Blacksmith,
                ForClass = SpecialistClass.Medic,
                DisplayName = "Triage Mail",
                Description = "Softmail. Armor and regen.",
                Cost = 350,
                ArmorMitigation = 0.18f,
                RegenPerSecond = 0.02f
            },
            new ShopItemDef
            {
                Id = ShopItemId.GeneCourage,
                Kind = ShopItemKind.ConsumableGene,
                Vendor = ShopVendor.Inn,
                DisplayName = "Gene: Valor",
                Description = "Legacy gene — unused.",
                Cost = 350,
                CourageBonus = 0.22f,
                DurationSeconds = 90f
            },
            new ShopItemDef
            {
                Id = ShopItemId.GeneWork,
                Kind = ShopItemKind.ConsumableGene,
                Vendor = ShopVendor.Inn,
                DisplayName = "Gene: Focus",
                Description = "Legacy gene — unused.",
                Cost = 300,
                WorkBonus = 0.28f,
                DurationSeconds = 75f
            },
            new ShopItemDef
            {
                Id = ShopItemId.GeneSwift,
                Kind = ShopItemKind.ConsumableGene,
                Vendor = ShopVendor.Inn,
                DisplayName = "Gene: Swift",
                Description = "Legacy gene — unused.",
                Cost = 280,
                SpeedBonus = 0.22f,
                DurationSeconds = 60f
            }
        };

        public static IReadOnlyList<ShopItemDef> All => Items;

        public static ShopItemDef Get(ShopItemId id)
        {
            for (int i = 0; i < Items.Count; i++)
                if (Items[i].Id == id) return Items[i];
            return null;
        }

        public static ShopItemDef BestAffordableSuit(int credits, ShopItemId current) =>
            BestGuildUpgrade(null, credits, current);

        public static ShopItemDef BestGuildUpgrade(SpecialistClass? cls, int credits, ShopItemId current)
        {
            ShopItemDef best = null;
            float bestScore = -1f;
            var cur = Get(current);
            float curScore = cur != null ? SuitScore(cur) : -1f;
            for (int i = 0; i < Items.Count; i++)
            {
                var it = Items[i];
                if (it.Vendor != ShopVendor.GuildHall) continue;
                if (it.Kind != ShopItemKind.PermanentSuit) continue;
                if (cls.HasValue && it.ForClass.HasValue && it.ForClass.Value != cls.Value) continue;
                if (it.Cost > credits) continue;
                if (current == it.Id) continue;
                float score = SuitScore(it);
                if (score <= curScore + 0.001f) continue;
                if (best == null || score > bestScore)
                {
                    best = it;
                    bestScore = score;
                }
            }

            return best;
        }

        /// <summary>Health at or below which a hero with this need buys a health potion.</summary>
        public static float HealthPotionThreshold(ShopNeed need)
        {
            switch (need)
            {
                case ShopNeed.Max: return 0.88f;
                case ShopNeed.High: return 0.8f;
                case ShopNeed.Medium: return 0.72f;
                case ShopNeed.Lower: return 0.5f;
                default: return -1f;
            }
        }

        /// <summary>
        /// Lower-need items are only bought with money to spare (Majesty 2: "buys if there is
        /// extra money"); Min-need items never.
        /// </summary>
        private static bool CanJustify(ShopNeed need, int cost, int credits, int spareMultiple)
        {
            if (need == ShopNeed.Min || cost > credits) return false;
            return need != ShopNeed.Lower || credits >= cost * spareMultiple;
        }

        public static ShopItemDef PreferredMarketBuy(
            SpecialistClass cls, int credits, float hp, ShopItemId accessory, ClassShopPriority? priority = null)
        {
            var p = priority ?? ClassShopPriority.Neutral(cls);

            // A hurt hero patches up first, at a health line set by how much the class values potions.
            var pot = Get(ShopItemId.HealthPotion);
            if (pot != null && hp < HealthPotionThreshold(p.healthPotion) && CanJustify(p.healthPotion, pot.Cost, credits, 4))
                return pot;

            ShopItemDef neckBuy = null;
            if (accessory != ShopItemId.RegenNecklace)
            {
                var neck = Get(ShopItemId.RegenNecklace);
                bool wants = p.accessory == ShopNeed.Max || hp < 0.92f;
                if (neck != null && wants && CanJustify(p.accessory, neck.Cost, credits, 2))
                    neckBuy = neck;
            }

            var mag = Get(ShopItemId.MagicPotion);
            ShopItemDef magBuy = mag != null && CanJustify(p.magicPotion, mag.Cost, credits, 4) ? mag : null;

            // Higher need first; on a tie the necklace (the bigger investment) wins, as before.
            if (neckBuy != null && magBuy != null)
                return p.magicPotion > p.accessory ? magBuy : neckBuy;
            return neckBuy ?? magBuy;
        }

        public static ShopItemDef PreferredGene(SpecialistClass cls, int credits)
        {
            return PreferredMarketBuy(cls, credits, 0.5f, ShopItemId.None);
        }

        public static ShopItemDef BestBlacksmithBuy(
            SpecialistClass cls, int credits, ShopItemId armor, ShopItemId weapon, ClassShopPriority? priority = null)
        {
            var p = priority ?? ClassShopPriority.Neutral(cls);
            ShopItemDef bestWeapon = null;
            ShopItemDef bestArmor = null;
            var curArmor = Get(armor);
            float curArmorScore = curArmor != null ? SuitScore(curArmor) : -1f;
            var curWeapon = Get(weapon);
            float curDmg = curWeapon != null ? curWeapon.DamageBonus : -0.01f;

            for (int i = 0; i < Items.Count; i++)
            {
                var it = Items[i];
                if (it.Vendor != ShopVendor.Blacksmith) continue;
                if (it.ForClass.HasValue && it.ForClass.Value != cls) continue;
                if (it.Cost > credits) continue;
                if (it.Kind == ShopItemKind.Weapon)
                {
                    if (it.Id == weapon) continue;
                    if (it.DamageBonus <= curDmg + 0.001f) continue;
                    if (bestWeapon == null || it.DamageBonus > bestWeapon.DamageBonus)
                        bestWeapon = it;
                }
                else if (it.Kind == ShopItemKind.PermanentSuit)
                {
                    if (it.Id == armor) continue;
                    if (SuitScore(it) <= curArmorScore + 0.001f) continue;
                    if (bestArmor == null || SuitScore(it) > SuitScore(bestArmor))
                        bestArmor = it;
                }
            }

            if (bestWeapon != null && !CanJustify(p.weapon, bestWeapon.Cost, credits, 2)) bestWeapon = null;
            if (bestArmor != null && !CanJustify(p.armor, bestArmor.Cost, credits, 2)) bestArmor = null;

            // The class's priorities decide first (Majesty 2 warriors armour up, rogues and
            // marksmen want the new weapon); equal need keeps the original rule.
            if (bestWeapon != null && bestArmor != null && p.weapon != p.armor)
                return p.weapon > p.armor ? bestWeapon : bestArmor;
            if (weapon == ShopItemId.None && bestWeapon != null) return bestWeapon;
            if (bestArmor != null && (bestWeapon == null || bestArmor.Cost <= bestWeapon.Cost))
                return bestArmor;
            return bestWeapon ?? bestArmor;
        }

        private static float SuitScore(ShopItemDef it)
        {
            if (it == null) return 0f;
            return it.ArmorMitigation * 2f + it.WorkBonus + it.SpeedBonus + it.RegenPerSecond * 4f;
        }
    }
}
