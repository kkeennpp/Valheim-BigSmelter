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
        public const string PluginVersion = "1.10.2";

        private const string BigCoalPrefab = "BigCoal";
        private const string BigCoalName = "Big Coal"; // must differ from vanilla coal's name, or the game treats them as the same item

        // Read by the Harmony patches at the bottom.
        internal const string BigSmelterPrefab = "piece_bigsmelter";
        internal const string BigKilnPrefab = "piece_bigkiln";
        internal static int WoodPerBigCoal = 1; // 1 = no change; only above 1 when the kiln makes Big Coal
        internal static bool BulkAddEnabled = true;
        internal static bool BulkAddVanilla = false;
        internal static bool AutoDump = true;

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
        private ConfigEntry<bool> _bulkAdd;
        private ConfigEntry<bool> _bulkAddVanilla;
        private ConfigEntry<bool> _stackOutput;
        private ConfigEntry<bool> _autoDump;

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
            _smelter.Requirements = Config.Bind("Smelter", "Recipe", "Grausten:40,MoltenCore:2,FlametalNew:5",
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
            _kiln.Requirements = Config.Bind("Kiln", "Recipe", "Grausten:40,MoltenCore:2",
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

            _bulkAdd = Config.Bind("Bulk Add", "Enabled", true,
                "Hold Shift while using the ore, wood or fuel slot to put in everything that fits, grouped by type.");
            _bulkAddVanilla = Config.Bind("Bulk Add", "VanillaPieces", false,
                "Also allow Shift bulk adding on vanilla smelters, kilns, blast furnaces and the like.");
            _stackOutput = Config.Bind("Output", "StackOutput", true,
                "Big pieces keep finished bars or Big Coal inside and drop them as full stacks. " +
                "Click the output spot to drop what's finished early. Restart to apply.");
            _autoDump = Config.Bind("Output", "AutoDump", true,
                "With StackOutput on: drop whatever is finished as soon as the queue runs out.");

            if (_bigCoalEnabled.Value)
                WoodPerBigCoal = Mathf.Max(1, _woodPerBigCoal.Value);
            BulkAddEnabled = _bulkAdd.Value;
            BulkAddVanilla = _bulkAddVanilla.Value;
            AutoDump = _stackOutput.Value && _autoDump.Value;

            SmelterPatches.Apply(new Harmony(PluginGUID), Logger);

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

            if (_stackOutput.Value)
                SetUpStackOutput(prefab, smelter, s.DisplayName);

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

        // ------------------------------------------------------------------ stacked output

        /// <summary>
        /// Turns on the game's own "spawn as a stack" option (the windmill uses it) and adds a clickable
        /// spot at the output, like the windmill's, to drop what's finished early.
        /// </summary>
        private void SetUpStackOutput(GameObject prefab, Smelter smelter, string displayName)
        {
            smelter.m_spawnStack = true;

            if (smelter.m_emptyOreSwitch != null) return; // already has one
            if (smelter.m_outputPoint == null)
            {
                Logger.LogWarning($"{displayName}: no output point found, so there's no spot to click for early collection.");
                return;
            }

            var go = new GameObject("empty_output");
            go.transform.SetParent(prefab.transform, false);
            // A little above the output, so the bars don't spawn inside the clickable spot.
            go.transform.position = smelter.m_outputPoint.position + Vector3.up * 0.7f * prefab.transform.localScale.y;
            go.layer = smelter.m_addOreSwitch != null ? smelter.m_addOreSwitch.gameObject.layer : prefab.layer;

            var col = go.AddComponent<SphereCollider>();
            col.radius = 0.45f;
            col.isTrigger = false;

            smelter.m_emptyOreSwitch = go.AddComponent<Switch>();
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
    /// Harmony patches on the game's Smelter (used by smelters, kilns, blast furnaces, windmills...).
    /// Each patch is applied on its own, so if a game update renames a method, only that feature turns off.
    /// </summary>
    internal static class SmelterPatches
    {
        private const string LeftoverKey = "madtongpu_bigkiln_leftover";
        private const string RpcAddOreBulk = "madtongpu_BigSmelter_AddOreBulk";
        private const string RpcAddFuelBulk = "madtongpu_BigSmelter_AddFuelBulk";
        private const string RpcRefund = "madtongpu_BigSmelter_Refund";

        // Valheim marks items made with devcommands as "cheated", and the smelter passes that mark on to the bars.
        // Bulk add keeps each item's real mark. It's sent as "PrefabName|1" (cheated) or "PrefabName|0".
        private static System.Reflection.FieldInfo _cheatField;
        private static System.Reflection.PropertyInfo _cheatProp;

        private static void FindCheatFlag()
        {
            var t = typeof(ItemDrop.ItemData);
            _cheatField = AccessTools.GetDeclaredFields(t).FirstOrDefault(f =>
                f.FieldType == typeof(bool) && f.Name.IndexOf("cheat", StringComparison.OrdinalIgnoreCase) >= 0);
            if (_cheatField == null)
                _cheatProp = AccessTools.GetDeclaredProperties(t).FirstOrDefault(pr =>
                    pr.PropertyType == typeof(bool) && pr.Name.IndexOf("cheat", StringComparison.OrdinalIgnoreCase) >= 0);
            _log.LogInfo(_cheatField != null ? $"Cheat mark: ItemData.{_cheatField.Name}."
                       : _cheatProp != null ? $"Cheat mark: ItemData.{_cheatProp.Name}."
                       : "No cheat mark found on items; bulk add treats every item as not cheated.");
        }

        private static bool IsCheated(ItemDrop.ItemData it)
        {
            try
            {
                if (_cheatField != null) return (bool)_cheatField.GetValue(it);
                if (_cheatProp != null) return (bool)_cheatProp.GetValue(it, null);
            }
            catch (Exception) { }
            return false;
        }

        private static void SetCheated(ItemDrop.ItemData it, bool value)
        {
            try
            {
                if (_cheatField != null) _cheatField.SetValue(it, value);
                else if (_cheatProp != null && _cheatProp.CanWrite) _cheatProp.SetValue(it, value, null);
            }
            catch (Exception) { }
        }

        private static string Pack(string prefab, bool cheated) => prefab + (cheated ? "|1" : "|0");

        private static void Unpack(string packed, out string prefab, out bool cheated)
        {
            int bar = packed.LastIndexOf('|');
            prefab = bar >= 0 ? packed.Substring(0, bar) : packed;
            cheated = bar >= 0 && packed.Substring(bar + 1) == "1";
        }

        private static BepInEx.Logging.ManualLogSource _log;

        // Private game methods we call.
        private static System.Reflection.MethodInfo _getQueueSize, _queueOre, _rpcAddOre, _getFuel, _setFuel, _getProcessed;

        private static bool _kilnRatioOnQueue; // true: ratio applied before stacking (full stacks); false: fallback on Spawn

        public static void Apply(Harmony harmony, BepInEx.Logging.ManualLogSource log)
        {
            _log = log;
            _getQueueSize = AccessTools.Method(typeof(Smelter), "GetQueueSize");
            _queueOre = AccessTools.GetDeclaredMethods(typeof(Smelter)).FirstOrDefault(m =>
                m.Name == "QueueOre" && m.GetParameters().Length >= 1 && m.GetParameters()[0].ParameterType == typeof(string));
            _rpcAddOre = AccessTools.GetDeclaredMethods(typeof(Smelter)).FirstOrDefault(m =>
                m.Name == "RPC_AddOre" && m.GetParameters().Length >= 2 &&
                m.GetParameters()[0].ParameterType == typeof(long) && m.GetParameters()[1].ParameterType == typeof(string));
            _getFuel = AccessTools.Method(typeof(Smelter), "GetFuel");
            _setFuel = AccessTools.Method(typeof(Smelter), "SetFuel", new[] { typeof(float) });
            _getProcessed = AccessTools.Method(typeof(Smelter), "GetProcessedQueueSize");
            FindCheatFlag();
            _log.LogInfo(_zinputGetButton != null
                ? $"Shift is read through ZInput.GetButton ({_zinputGetButton.GetParameters().Length} parameters)."
                : "ZInput.GetButton not found; Shift is read with Unity's key check.");

            // Big Kiln: 2 wood per Big Coal. Prefer counting before the output is stacked, so stacks come out full.
            _kilnRatioOnQueue = Patch(harmony, "QueueProcessed", prefix: nameof(QueueProcessedPrefix));
            if (!_kilnRatioOnQueue)
                Patch(harmony, "Spawn", prefix: nameof(SpawnPrefix));

            // Bulk adding with Shift.
            if (DebugBulk)
                _log.LogInfo("Smelter methods: " + string.Join("; ", AccessTools.GetDeclaredMethods(typeof(Smelter))
                    .Select(m => $"{m.Name}({string.Join(", ", m.GetParameters().Select(x => x.ParameterType.Name + " " + x.Name))})")));

            bool canBulk = _getQueueSize != null && (_queueOre != null || _rpcAddOre != null) && _getFuel != null && _setFuel != null;
            Patch(harmony, "Awake", postfix: nameof(AwakePostfix));
            if (!canBulk)
                _log.LogWarning($"Bulk add is off: the game's smelter code has changed (GetQueueSize={_getQueueSize != null}, " +
                                $"QueueOre={_queueOre != null}, RPC_AddOre={_rpcAddOre != null}, GetFuel={_getFuel != null}, SetFuel={_setFuel != null}).");
            else
            {
                _log.LogInfo(_queueOre != null ? "Bulk add uses QueueOre." : "Bulk add uses RPC_AddOre.");
                Patch(harmony, "OnAddOre", prefix: nameof(OnAddOrePrefix));
                Patch(harmony, "OnAddFuel", prefix: nameof(OnAddFuelPrefix));
            }

            // Auto-dump when the queue runs out.
            if (_getQueueSize != null && _getProcessed != null)
                Patch(harmony, "UpdateSmelter", postfix: nameof(UpdateSmelterPostfix));
            else
                _log.LogWarning("Auto-dump is off: the game's smelter code has changed (queue methods not found).");
        }

        private static bool Patch(Harmony harmony, string method, string prefix = null, string postfix = null)
        {
            var target = AccessTools.Method(typeof(Smelter), method);
            if (target == null)
            {
                _log.LogWarning($"Smelter.{method} not found; the feature that needs it is off.");
                return false;
            }
            try
            {
                harmony.Patch(target,
                    prefix: prefix != null ? new HarmonyMethod(typeof(SmelterPatches), prefix) : null,
                    postfix: postfix != null ? new HarmonyMethod(typeof(SmelterPatches), postfix) : null);
                _log.LogInfo($"Patched Smelter.{method}.");
                return true;
            }
            catch (Exception e)
            {
                _log.LogWarning($"Couldn't patch Smelter.{method}: {e.Message}");
                return false;
            }
        }

        private static bool IsBig(Smelter s) =>
            s.gameObject.name.StartsWith(BigSmelterPlugin.BigSmelterPrefab) ||
            s.gameObject.name.StartsWith(BigSmelterPlugin.BigKilnPrefab);

        private static bool IsBigKiln(Smelter s) => s.gameObject.name.StartsWith(BigSmelterPlugin.BigKilnPrefab);

        /// <summary>
        /// Shift, read through Valheim's own input first (the same "AltPlace" button bulk crafting uses),
        /// then Unity's plain key check as a backup.
        /// </summary>
        private static bool ShiftHeld()
        {
            try
            {
                if (_zinputGetButton != null && (ZButton("AltPlace") || ZButton("JoyAltPlace")))
                    return true;
            }
            catch (Exception) { }
            try
            {
                return Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            }
            catch (Exception) { return false; }
        }

        // Valheim's ZInput lives in another game DLL, so it's found by name at runtime instead of referenced.
        // Takes any GetButton(string, ...) and fills the other parameters with their defaults.
        private static readonly System.Reflection.MethodInfo _zinputGetButton = FindGetButton();
        private static object[] _zinputDefaults;

        private static System.Reflection.MethodInfo FindGetButton()
        {
            var type = AccessTools.TypeByName("ZInput");
            if (type == null) return null;
            var m = AccessTools.GetDeclaredMethods(type).FirstOrDefault(x =>
                x.IsStatic && x.Name == "GetButton" && x.ReturnType == typeof(bool) &&
                x.GetParameters().Length >= 1 && x.GetParameters()[0].ParameterType == typeof(string) &&
                x.GetParameters().Skip(1).All(p => p.IsOptional));
            if (m != null)
                _zinputDefaults = m.GetParameters().Skip(1).Select(p => p.DefaultValue).ToArray();
            return m;
        }

        private static bool ZButton(string name) =>
            (bool)_zinputGetButton.Invoke(null, new object[] { name }.Concat(_zinputDefaults).ToArray());

        // Set to true to log every slot use, finished item and dump (for troubleshooting).
        internal static bool DebugBulk = false;

        private static void DebugLog(Smelter s, string slot, ItemDrop.ItemData item)
        {
            if (!DebugBulk) return;
            _log.LogInfo($"[BulkAdd] {slot} used on '{s.gameObject.name}': big={IsBig(s)}, shift={ShiftHeld()}, " +
                         $"enabled={BigSmelterPlugin.BulkAddEnabled}, item={(item == null ? "none (from inventory)" : item.m_shared.m_name)}, " +
                         $"queue={QueueSize(s)}/{s.m_maxOre}");
        }

        private static bool BulkAllowed(Smelter s) =>
            BigSmelterPlugin.BulkAddEnabled && (IsBig(s) || BigSmelterPlugin.BulkAddVanilla) && ShiftHeld();

        // ---------------------------------------------------------------- Big Kiln wood ratio

        /// <summary>Lets only every Nth finished wood through as a Big Coal. The leftover is saved on the kiln.</summary>
        private static bool CountWood(Smelter s, ref int amount)
        {
            int perCoal = BigSmelterPlugin.WoodPerBigCoal;
            if (perCoal <= 1 || !IsBigKiln(s)) return true;

            var nview = s.GetComponent<ZNetView>();
            if (nview == null || !nview.IsValid()) return true;
            ZDO zdo = nview.GetZDO();

            int total = amount + zdo.GetInt(LeftoverKey, 0);
            amount = total / perCoal;
            zdo.Set(LeftoverKey, total % perCoal);
            return amount > 0;
        }

        private static bool QueueProcessedPrefix(Smelter __instance)
        {
            if (DebugBulk && IsBig(__instance))
                _log.LogInfo($"[Output] '{__instance.gameObject.name}' finished one item, spawnStack={__instance.m_spawnStack}");
            int one = 1;
            return CountWood(__instance, ref one);
        }

        private static bool SpawnPrefix(Smelter __instance, ref int __1)
        {
            return CountWood(__instance, ref __1);
        }

        // ---------------------------------------------------------------- bulk add

        /// <summary>Registers our bulk-add messages, so a whole stack goes over the network in one message.</summary>
        private static void AwakePostfix(Smelter __instance)
        {
            if (DebugBulk && IsBig(__instance))
                _log.LogInfo($"[Output] '{__instance.gameObject.name}' woke up: spawnStack={__instance.m_spawnStack}, " +
                             $"clickSpot={(__instance.m_emptyOreSwitch != null)}, maxOre={__instance.m_maxOre}");

            var nview = __instance.GetComponent<ZNetView>();
            if (nview == null || !nview.IsValid()) return;

            if (_getQueueSize == null || (_queueOre == null && _rpcAddOre == null)) return;

            Smelter smelter = __instance;
            nview.Register<string, int>(RpcAddOreBulk, (sender, packed, count) =>
            {
                if (!nview.IsOwner()) return;
                Unpack(packed, out string ore, out bool cheated);
                int added = OwnerAddOre(smelter, nview, ore, cheated, count);
                if (added < count)
                    nview.InvokeRPC(sender, RpcRefund, packed, count - added); // give back what didn't go in
            });
            nview.Register<string, int>(RpcRefund, (sender, packed, count) =>
            {
                Unpack(packed, out string item, out bool cheated);
                Refund(item, cheated, count);
            });
            nview.Register<int>(RpcAddFuelBulk, (sender, count) => OwnerAddFuel(smelter, nview, count));
        }

        private static int QueueSize(Smelter s) => (int)_getQueueSize.Invoke(s, null);
        private static float Fuel(Smelter s) => (float)_getFuel.Invoke(s, null);

        private static bool Accepts(Smelter s, ItemDrop.ItemData item) =>
            item?.m_dropPrefab != null &&
            s.m_conversion.Any(c => c.m_from != null && c.m_from.gameObject.name == item.m_dropPrefab.name);

        private static bool OnAddOrePrefix(Smelter __instance, Humanoid __1, ItemDrop.ItemData __2, ref bool __result)
        {
            DebugLog(__instance, "Ore/wood slot", __2);
            if (!BulkAllowed(__instance) || __1 == null) return true;

            int space = __instance.m_maxOre - QueueSize(__instance);
            if (space <= 0) return true; // let the game show its "full" message

            Inventory inv = __1.GetInventory();
            var nview = __instance.GetComponent<ZNetView>();

            // One kind if the player used a specific item, otherwise everything it accepts, grouped by kind
            // in inventory order, so the output only switches kind once per group.
            var kinds = new List<ItemDrop.ItemData>();
            if (__2 != null)
            {
                if (!Accepts(__instance, __2)) return true; // let the game show its "can't use that" message
                kinds.Add(__2);
            }
            else
            {
                foreach (var it in inv.GetAllItems())
                    if (Accepts(__instance, it) && !kinds.Any(k => k.m_dropPrefab.name == it.m_dropPrefab.name))
                        kinds.Add(it);
            }
            if (kinds.Count == 0) return true; // let the game show its "nothing to add" message

            int added = 0;
            var parts = new List<string>();
            foreach (var kind in kinds)
            {
                if (space <= 0) break;
                string prefabName = kind.m_dropPrefab.name;
                int clean = 0, cheated = 0;

                // Take from each stack of this kind, keeping track of which items carry the cheat mark.
                var stacks = inv.GetAllItems().Where(it => it.m_dropPrefab != null && it.m_dropPrefab.name == prefabName).ToList();
                foreach (var stack in stacks)
                {
                    if (space <= 0) break;
                    int take = Mathf.Min(stack.m_stack, space);
                    if (take <= 0) continue;
                    bool isCheated = IsCheated(stack);
                    inv.RemoveItem(stack, take);
                    if (isCheated) cheated += take; else clean += take;
                    space -= take;
                }

                if (clean > 0) nview.InvokeRPC(RpcAddOreBulk, Pack(prefabName, false), clean);
                if (cheated > 0) nview.InvokeRPC(RpcAddOreBulk, Pack(prefabName, true), cheated);

                int n = clean + cheated;
                if (n <= 0) continue;
                added += n;
                parts.Add($"{n} {kind.m_shared.m_name}");
            }

            if (added == 0) return true;
            __1.Message(MessageHud.MessageType.Center, "$msg_added " + string.Join(", ", parts));
            __result = true;
            return false;
        }

        private static bool OnAddFuelPrefix(Smelter __instance, Humanoid __1, ItemDrop.ItemData __2, ref bool __result)
        {
            DebugLog(__instance, "Fuel slot", __2);
            if (!BulkAllowed(__instance) || __1 == null || __instance.m_fuelItem == null) return true;

            string fuelName = __instance.m_fuelItem.m_itemData.m_shared.m_name;
            if (__2 != null && __2.m_shared.m_name != fuelName) return true; // wrong item: the game's message

            int space = __instance.m_maxFuel - Mathf.CeilToInt(Fuel(__instance));
            if (space <= 0) return true; // the game's "full" message

            Inventory inv = __1.GetInventory();
            int n = Mathf.Min(inv.CountItems(fuelName), space);
            if (n <= 0) return true; // the game's "you don't have any" message

            inv.RemoveItem(fuelName, n);
            __instance.GetComponent<ZNetView>().InvokeRPC(RpcAddFuelBulk, n);
            __1.Message(MessageHud.MessageType.Center, $"$msg_added {n} {fuelName}");
            __result = true;
            return false;
        }

        // Runs on the player who owns (simulates) the smelter. Effects play once, not once per item.
        // The sender already checked the space; if two players bulk add at the same moment, the extra is not queued.
        /// <summary>Queues up to count ore and returns how many actually went in.</summary>
        private static int OwnerAddOre(Smelter s, ZNetView nview, string ore, bool cheated, int count)
        {
            int before = QueueSize(s);
            try { OwnerAddOreInner(s, ore, cheated, count); }
            catch (Exception e) { _log.LogError($"[BulkAdd] adding {count} {ore} failed: {e.InnerException?.Message ?? e.Message}"); }
            int added = Mathf.Max(0, QueueSize(s) - before);
            if (DebugBulk) _log.LogInfo($"[BulkAdd] owner queued {added} of {count} {ore} (queue {QueueSize(s)}/{s.m_maxOre}).");
            return added;
        }

        private static void OwnerAddOreInner(Smelter s, string ore, bool cheated, int count)
        {
            if (!s.m_conversion.Any(c => c.m_from != null && c.m_from.gameObject.name == ore))
            {
                _log.LogWarning($"[BulkAdd] '{s.gameObject.name}' doesn't accept '{ore}'.");
                return;
            }

            int n = Mathf.Min(count, s.m_maxOre - QueueSize(s));
            if (n <= 0) return;

            int start = QueueSize(s);
            bool usedQueueOre = false;
            if (_queueOre != null)
            {
                usedQueueOre = true;
                var extraParams = _queueOre.GetParameters().Skip(1).ToArray();
                for (int i = 0; i < n; i++)
                {
                    var args = new List<object> { ore };
                    foreach (var prm in extraParams)
                        args.Add(prm.ParameterType == typeof(bool) ? (object)cheated
                               : prm.IsOptional ? prm.DefaultValue
                               : prm.ParameterType.IsValueType ? Activator.CreateInstance(prm.ParameterType) : null);
                    _queueOre.Invoke(s, args.ToArray());
                }
            }

            // If QueueOre didn't add anything, try the game's own "add one ore" handler instead.
            if ((!usedQueueOre || QueueSize(s) == start) && _rpcAddOre != null)
            {
                if (usedQueueOre) _log.LogWarning("[BulkAdd] QueueOre added nothing; trying RPC_AddOre.");
                // The game's own "add one ore" handler, run n times with its sound muted, then played once.
                EffectList effects = s.m_oreAddedEffects;
                s.m_oreAddedEffects = new EffectList();
                try
                {
                    var tail = _rpcAddOre.GetParameters().Skip(2)
                        .Select(prm => prm.ParameterType == typeof(bool) ? (object)cheated
                                     : prm.ParameterType.IsValueType ? Activator.CreateInstance(prm.ParameterType) : null)
                        .ToArray();
                    for (int i = 0; i < n; i++)
                        _rpcAddOre.Invoke(s, new object[] { 0L, ore }.Concat(tail).ToArray());
                }
                finally { s.m_oreAddedEffects = effects; }
            }
            s.m_oreAddedEffects.Create(s.transform.position, s.transform.rotation);
        }

        private static void OwnerAddFuel(Smelter s, ZNetView nview, int count)
        {
            if (!nview.IsOwner()) return;
            float fuel = Fuel(s);
            float add = Mathf.Min(count, s.m_maxFuel - fuel);
            if (add <= 0) return;
            _setFuel.Invoke(s, new object[] { fuel + add });
            s.m_fuelAddedEffects.Create(s.transform.position, s.transform.rotation);
        }

        /// <summary>Puts items that didn't fit back in the local player's inventory, or drops them at their feet.</summary>
        private static void Refund(string prefabName, bool cheated, int count)
        {
            var player = Player.m_localPlayer;
            var prefab = ObjectDB.instance?.GetItemPrefab(prefabName);
            var drop = prefab?.GetComponent<ItemDrop>();
            if (player == null || drop == null || count <= 0) return;

            _log.LogInfo($"[BulkAdd] giving back {count} {prefabName}.");
            int maxStack = Mathf.Max(1, drop.m_itemData.m_shared.m_maxStackSize);
            Inventory inv = player.GetInventory();
            while (count > 0)
            {
                int n = Mathf.Min(count, maxStack);
                var item = drop.m_itemData.Clone();
                item.m_dropPrefab = prefab;
                item.m_stack = n;
                SetCheated(item, cheated);
                if (!inv.AddItem(item))
                    ItemDrop.DropItem(item, n, player.transform.position + player.transform.forward + Vector3.up, Quaternion.identity);
                count -= n;
            }
        }

        // ---------------------------------------------------------------- auto-dump

        /// <summary>When a Big piece's queue runs out, drop whatever finished output it's still holding.</summary>
        private static void UpdateSmelterPostfix(Smelter __instance)
        {
            if (!BigSmelterPlugin.AutoDump || !__instance.m_spawnStack || !IsBig(__instance)) return;

            var nview = __instance.GetComponent<ZNetView>();
            if (nview == null || !nview.IsValid() || !nview.IsOwner()) return;

            if (QueueSize(__instance) == 0)
            {
                int held = (int)_getProcessed.Invoke(__instance, null);
                if (held > 0)
                {
                    if (DebugBulk) _log.LogInfo($"[Output] '{__instance.gameObject.name}' queue ran out, dropping {held}.");
                    nview.InvokeRPC("RPC_EmptyProcessed");
                }
            }
        }
    }
}
