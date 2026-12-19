using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using Jotunn.Configs;
using Jotunn.Entities;
using Jotunn.Managers;
using Jotunn.Utils;
using UnityEngine;

namespace BigSmelter
{
    [BepInPlugin(PluginGUID, PluginName, PluginVersion)]
    [BepInDependency(Jotunn.Main.ModGuid)]
    // The new pieces and item are networked prefabs, so every client and the server need the mod.
    [NetworkCompatibility(CompatibilityLevel.EveryoneMustHaveMod, VersionStrictness.Minor)]
    public class BigSmelterPlugin : BaseUnityPlugin
    {
        public const string PluginGUID = "madtongpu.bigsmelter";
        public const string PluginName = "Big Smelter";
        public const string PluginVersion = "1.9.1";

        private const string BigCoalPrefab = "BigCoal";
        private const string BigCoalName = "Big Coal"; // must differ from vanilla coal's name, or the game treats them as the same item

        // Read by the Harmony patch at the bottom.
        internal const string BigKilnPrefab = "piece_bigkiln";
        internal static int WoodPerBigCoal = 1; // 1 = no change; only above 1 when the kiln makes Big Coal

        /// <summary>Settings for one scaled-up copy of a vanilla Smelter-based piece.</summary>
        private class BigPieceSettings
        {
            public string PrefabName;
            public string ModelPrefab;        // vanilla piece whose model (and Smelter component) is cloned
            public string ConversionsPrefab;  // vanilla piece whose ore -> product list is used (null = keep the model's)
            public string DisplayName;
            public string Description;
            public bool UsesFuel;             // smelter: burns coal. kiln: no fuel.
            public bool MakesBigCoal;         // kiln: outputs Big Coal instead of Coal

            public ConfigEntry<bool> Enabled;
            public ConfigEntry<float> Scale;   // width and depth
            public ConfigEntry<float> Height;
            public ConfigEntry<int> MaxInput;
            public ConfigEntry<int> MaxFuel;        // smelter only
            public ConfigEntry<int> FuelPerProduct; // smelter only
            public ConfigEntry<float> SpeedMultiplier;
            public ConfigEntry<string> Requirements;

            public ConfigEntry<string> StoneColor;
            public ConfigEntry<float> StoneColorAmount;
            public ConfigEntry<float> FireBrightness;
            public ConfigEntry<string> FireColor;
            public ConfigEntry<float> FireColorAmount;
        }

        private BigPieceSettings _smelter;
        private BigPieceSettings _kiln;

        private ConfigEntry<bool> _bigCoalEnabled;
        private ConfigEntry<float> _bigCoalScale;
        private ConfigEntry<int> _woodPerBigCoal;

        private void Awake()
        {
            _bigCoalEnabled = Config.Bind("Big Coal", "Enabled", true,
                "The Big Kiln makes Big Coal and the Big Smelter burns it. If false, both use normal coal. Restart to apply.");
            _bigCoalScale = Config.Bind("Big Coal", "Scale", 1.5f,
                "Size of a Big Coal chunk compared to normal coal (when dropped or held).");

            // ---------- Big Smelter (blast furnace model, smelter recipes) ----------
            _smelter = new BigPieceSettings
            {
                PrefabName = "piece_bigsmelter",
                ModelPrefab = "blastfurnace",
                ConversionsPrefab = "smelter",
                DisplayName = "Big Smelter",
                Description = "A huge furnace that holds a lot more ore and smelts it faster.",
                UsesFuel = true,
            };
            _smelter.Enabled = Config.Bind("Smelter", "Enabled", true, "Add the Big Smelter. Restart to apply.");
            _smelter.Scale = Config.Bind("Smelter", "Scale", 1.25f,
                "Width and depth compared to the vanilla blast furnace (1.25 = 1.25x as wide). Restart to apply.");
            _smelter.Height = Config.Bind("Smelter", "Height", 1.25f,
                "Height compared to the vanilla blast furnace (1.25 = 1.25x as tall). Restart to apply.");
            _smelter.MaxInput = Config.Bind("Smelter", "MaxOre", 100, "How many ore it can queue (vanilla: 10).");
            _smelter.MaxFuel = Config.Bind("Smelter", "MaxFuel", 0,
                "How much fuel it can hold. 0 = enough to smelt a full ore queue (MaxOre x FuelPerBar).");
            _smelter.FuelPerProduct = Config.Bind("Smelter", "FuelPerBar", 1,
                "Big Coal burned per bar (vanilla smelter: 2 normal coal). Ignored when Big Coal is off.");
            _smelter.SpeedMultiplier = Config.Bind("Smelter", "SpeedMultiplier", 2f,
                "How much faster it smelts than the vanilla smelter (2 = twice as fast, 15 s per bar).");
            _smelter.Requirements = Config.Bind("Smelter", "Recipe", "Grausten:60,MoltenCore:2,FlametalNew:5",
                "Build cost as ItemID:amount pairs, comma separated.");
            _smelter.StoneColor = Config.Bind("Smelter Looks", "StoneColor", "#5A524E",
                "Color the stone is tinted toward (HTML color). The default is a dark Grausten grey.");
            _smelter.StoneColorAmount = Config.Bind("Smelter Looks", "StoneColorAmount", 0.7f,
                "How strongly to tint the stone (0 = vanilla, 1 = full StoneColor).");
            _smelter.FireBrightness = Config.Bind("Smelter Looks", "FireBrightness", 1.8f,
                "Multiplier for the fire's light (1 = vanilla).");
            _smelter.FireColor = Config.Bind("Smelter Looks", "FireColor", "#FF7A1A",
                "Color the fire is tinted toward (HTML color).");
            _smelter.FireColorAmount = Config.Bind("Smelter Looks", "FireColorAmount", 0.7f,
                "How strongly to tint the fire toward FireColor (0 = vanilla color, 1 = exactly FireColor).");

            // ---------- Big Charcoal Kiln ----------
            _kiln = new BigPieceSettings
            {
                PrefabName = BigKilnPrefab,
                ModelPrefab = "charcoal_kiln",
                DisplayName = "Big Charcoal Kiln",
                Description = "A huge charcoal kiln that holds a lot more wood and burns it faster.",
                UsesFuel = false,
                MakesBigCoal = true,
            };
            _kiln.Enabled = Config.Bind("Kiln", "Enabled", true, "Add the Big Charcoal Kiln. Restart to apply.");
            _kiln.Scale = Config.Bind("Kiln", "Scale", 1f,
                "Width and depth compared to the vanilla kiln (1 = same width). Restart to apply.");
            _kiln.Height = Config.Bind("Kiln", "Height", 1.5f,
                "Height compared to the vanilla kiln (1.5 = 1.5x as tall). Restart to apply.");
            _kiln.MaxInput = Config.Bind("Kiln", "MaxWood", 100, "How much wood it can queue (vanilla: 25).");
            _woodPerBigCoal = Config.Bind("Kiln", "WoodPerBigCoal", 2,
                "Wood needed for each Big Coal. Ignored when Big Coal is off.");
            _kiln.SpeedMultiplier = Config.Bind("Kiln", "SpeedMultiplier", 2f,
                "How much faster it works than the vanilla kiln (2 = twice as fast).");
            _kiln.Requirements = Config.Bind("Kiln", "Recipe", "Grausten:60,MoltenCore:2",
                "Build cost as ItemID:amount pairs, comma separated.");
            _kiln.StoneColor = Config.Bind("Kiln Looks", "StoneColor", "#5A524E",
                "Color the kiln is tinted toward (HTML color). The default is a dark Grausten grey.");
            _kiln.StoneColorAmount = Config.Bind("Kiln Looks", "StoneColorAmount", 0.7f,
                "How strongly to tint the kiln (0 = vanilla, 1 = full StoneColor).");
            _kiln.FireBrightness = Config.Bind("Kiln Looks", "FireBrightness", 1.25f,
                "Multiplier for the fire's light (1 = vanilla).");
            _kiln.FireColor = Config.Bind("Kiln Looks", "FireColor", "#FF7A1A",
                "Color the fire is tinted toward (HTML color).");
            _kiln.FireColorAmount = Config.Bind("Kiln Looks", "FireColorAmount", 0.4f,
                "How strongly to tint the fire toward FireColor (0 = vanilla color, 1 = exactly FireColor).");

            if (_bigCoalEnabled.Value)
                WoodPerBigCoal = Mathf.Max(1, _woodPerBigCoal.Value);

            new Harmony(PluginGUID).PatchAll();

            PrefabManager.OnVanillaPrefabsAvailable += AddContent;
        }

        private void AddContent()
        {
            try
            {
                ItemDrop bigCoal = _bigCoalEnabled.Value ? AddBigCoal() : null;

                if (_smelter.Enabled.Value) AddBigPiece(_smelter, bigCoal);
                if (_kiln.Enabled.Value) AddBigPiece(_kiln, bigCoal);
            }
            finally
            {
                // Jotunn keeps custom content for the whole session, so only add it once.
                PrefabManager.OnVanillaPrefabsAvailable -= AddContent;
            }
        }

        /// <summary>Clones vanilla Coal into a bigger "Big Coal" item. It has no crafting recipe; only the Big Kiln makes it.</summary>
        private ItemDrop AddBigCoal()
        {
            var item = new CustomItem(BigCoalPrefab, "Coal");
            GameObject prefab = item.ItemPrefab;

            // The game resets a dropped item's own scale, so scale the model inside it and its collision instead.
            float scale = Mathf.Max(0.1f, _bigCoalScale.Value);
            foreach (Transform child in prefab.transform)
                child.localScale *= scale;
            foreach (var col in prefab.GetComponents<Collider>())
            {
                switch (col)
                {
                    case BoxCollider b: b.size *= scale; b.center *= scale; break;
                    case SphereCollider sp: sp.radius *= scale; sp.center *= scale; break;
                    case CapsuleCollider cc: cc.radius *= scale; cc.height *= scale; cc.center *= scale; break;
                }
            }

            var drop = prefab.GetComponent<ItemDrop>();
            var shared = drop.m_itemData.m_shared;
            shared.m_name = BigCoalName;
            shared.m_description = "A big chunk of coal from the Big Charcoal Kiln. Fuel for the Big Smelter.";

            ItemManager.Instance.AddItem(item);
            Logger.LogInfo($"Added {BigCoalName}: scale {scale}.");
            return drop;
        }

        private void AddBigPiece(BigPieceSettings s, ItemDrop bigCoal)
        {
            var pieceConfig = new PieceConfig
            {
                Name = s.DisplayName,
                Description = s.Description,
                PieceTable = PieceTables.Hammer,
                Category = PieceCategories.Crafting,
                Requirements = ParseRequirements(s.Requirements.Value, s.DisplayName),
            };

            // Clones the vanilla piece, keeping its model, effects and Smelter setup.
            var piece = new CustomPiece(s.PrefabName, s.ModelPrefab, pieceConfig);
            GameObject prefab = piece.PiecePrefab;

            // Size
            float scale = Mathf.Max(0.1f, s.Scale.Value);
            float height = Mathf.Max(0.1f, s.Height.Value);
            prefab.transform.localScale = new Vector3(scale, height, scale);

            // Fire and smoke particles ignore parent scale by default, so make them follow it.
            foreach (var ps in prefab.GetComponentsInChildren<ParticleSystem>(true))
            {
                var main = ps.main;
                main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            }

            var smelter = prefab.GetComponent<Smelter>();
            if (smelter == null)
            {
                Logger.LogError($"Vanilla prefab '{s.ModelPrefab}' has no Smelter component; {s.DisplayName} was not added.");
                return;
            }

            // Use another piece's recipes (the blast furnace model smelting copper, tin, iron, silver...)
            if (!string.IsNullOrEmpty(s.ConversionsPrefab))
            {
                var source = PrefabManager.Instance.GetPrefab(s.ConversionsPrefab)?.GetComponent<Smelter>();
                if (source != null)
                {
                    smelter.m_conversion = source.m_conversion
                        .Select(c => new Smelter.ItemConversion { m_from = c.m_from, m_to = c.m_to })
                        .ToList();
                }
                else
                {
                    Logger.LogWarning($"Couldn't find '{s.ConversionsPrefab}' to copy its recipes; {s.DisplayName} keeps the {s.ModelPrefab} recipes.");
                }
            }

            smelter.m_name = s.DisplayName;
            smelter.m_maxOre = Mathf.Max(1, s.MaxInput.Value);

            if (s.MakesBigCoal && bigCoal != null)
            {
                // Every wood type now turns into Big Coal instead of Coal.
                smelter.m_conversion = smelter.m_conversion
                    .Select(c => new Smelter.ItemConversion { m_from = c.m_from, m_to = bigCoal })
                    .ToList();
            }

            if (s.UsesFuel)
            {
                if (bigCoal != null)
                {
                    smelter.m_fuelItem = bigCoal;
                    smelter.m_fuelPerProduct = Mathf.Max(1, s.FuelPerProduct.Value);
                }

                smelter.m_maxFuel = s.MaxFuel.Value > 0
                    ? s.MaxFuel.Value
                    : smelter.m_maxOre * Mathf.Max(1, smelter.m_fuelPerProduct);
            }

            float speed = Mathf.Max(0.01f, s.SpeedMultiplier.Value);
            smelter.m_secPerProduct /= speed;

            TintStone(prefab, s);
            if (s.FireBrightness != null) TintFire(prefab, s);

            PieceManager.Instance.AddPiece(piece);

            string fuelInfo = s.UsesFuel
                ? $", holds {smelter.m_maxFuel} {smelter.m_fuelItem.m_itemData.m_shared.m_name}, {smelter.m_fuelPerProduct} per product"
                : "";
            string outputInfo = s.MakesBigCoal && bigCoal != null ? $", makes 1 Big Coal per {WoodPerBigCoal} wood" : "";
            Logger.LogInfo($"Added {s.DisplayName}: width {scale}, height {height}, {smelter.m_maxOre} input{fuelInfo}{outputInfo}, " +
                           $"{smelter.m_secPerProduct:0.#}s per product.");
        }

        // ------------------------------------------------------------------ looks

        /// <summary>
        /// Darkens the building's own materials (the ones using Valheim's piece shader) toward StoneColor.
        /// Fire, glow and other effect materials use different shaders, so they're left alone.
        /// </summary>
        private void TintStone(GameObject prefab, BigPieceSettings s)
        {
            float amount = Mathf.Clamp01(s.StoneColorAmount.Value);
            if (amount <= 0f) return;

            Color tint = Color.Lerp(Color.white, ParseColor(s.StoneColor.Value, new Color(0.35f, 0.32f, 0.3f)), amount);
            var copies = new Dictionary<Material, Material>(); // copy each material once, so the vanilla piece isn't changed

            foreach (var r in prefab.GetComponentsInChildren<Renderer>(true))
            {
                if (r is ParticleSystemRenderer) continue;

                Material[] mats = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    Material orig = mats[i];
                    if (orig == null || orig.shader == null || orig.shader.name != "Custom/Piece" || !orig.HasProperty("_Color"))
                        continue;

                    if (!copies.TryGetValue(orig, out Material copy))
                    {
                        copy = new Material(orig) { name = orig.name + "_" + s.PrefabName };
                        copy.color = orig.color * tint;
                        copies[orig] = copy;
                    }
                    mats[i] = copy;
                    changed = true;
                }
                if (changed) r.sharedMaterials = mats;
            }

            if (copies.Count == 0)
                Logger.LogWarning($"{s.DisplayName}: found no building materials to darken.");
        }

        private static readonly string[] FireWords = { "fire", "flame", "ember", "spark", "glow", "lava", "burn" };

        private void TintFire(GameObject prefab, BigPieceSettings s)
        {
            float brightness = Mathf.Max(0f, s.FireBrightness.Value);
            Color target = ParseColor(s.FireColor.Value, new Color(1f, 0.48f, 0.1f));
            float amount = Mathf.Clamp01(s.FireColorAmount.Value);

            foreach (var light in prefab.GetComponentsInChildren<Light>(true))
            {
                light.intensity *= brightness;
                light.color = Color.Lerp(light.color, target, amount);
            }

            // Only tint particles that look like fire by name, so the smoke stays grey.
            foreach (var ps in prefab.GetComponentsInChildren<ParticleSystem>(true))
            {
                string n = ps.gameObject.name.ToLowerInvariant();
                if (!FireWords.Any(n.Contains)) continue;

                var main = ps.main;
                var sc = main.startColor;
                switch (sc.mode)
                {
                    case ParticleSystemGradientMode.Color:
                        main.startColor = new ParticleSystem.MinMaxGradient(Color.Lerp(sc.color, target, amount));
                        break;
                    case ParticleSystemGradientMode.TwoColors:
                        main.startColor = new ParticleSystem.MinMaxGradient(
                            Color.Lerp(sc.colorMin, target, amount), Color.Lerp(sc.colorMax, target, amount));
                        break;
                }
            }
        }

        // ------------------------------------------------------------------ helpers

        private RequirementConfig[] ParseRequirements(string text, string displayName)
        {
            var list = new List<RequirementConfig>();
            foreach (string raw in (text ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string part = raw.Trim();
                if (part.Length == 0) continue;

                string[] kv = part.Split(':');
                if (kv.Length == 2 && int.TryParse(kv[1].Trim(), out int amount) && amount > 0)
                    list.Add(new RequirementConfig { Item = kv[0].Trim(), Amount = amount, Recover = true });
                else
                    Logger.LogWarning($"{displayName}: couldn't read recipe entry '{part}' (use ItemID:amount).");
            }
            return list.ToArray();
        }

        private static Color ParseColor(string html, Color fallback) =>
            ColorUtility.TryParseHtmlString(html?.Trim(), out Color c) ? c : fallback;
    }

    /// <summary>
    /// The game's kiln always makes one item per wood. For the Big Kiln, this counts the finished wood
    /// and only lets every Nth one through as Big Coal. The leftover count is saved on the kiln, so it
    /// carries over between sessions.
    /// </summary>
    [HarmonyPatch(typeof(Smelter), "Spawn")]
    internal static class BigKilnSpawnPatch
    {
        private const string LeftoverKey = "madtongpu_bigkiln_leftover";

        private static bool Prefix(Smelter __instance, ref int stack)
        {
            int perCoal = BigSmelterPlugin.WoodPerBigCoal;
            if (perCoal <= 1) return true;
            if (!__instance.gameObject.name.StartsWith(BigSmelterPlugin.BigKilnPrefab)) return true;

            var nview = __instance.GetComponent<ZNetView>();
            if (nview == null || !nview.IsValid()) return true;
            ZDO zdo = nview.GetZDO();

            int total = stack + zdo.GetInt(LeftoverKey, 0);
            stack = total / perCoal;
            zdo.Set(LeftoverKey, total % perCoal);

            // Not enough wood for a Big Coal yet: skip spawning (and the produce effect).
            return stack > 0;
        }
    }
}
