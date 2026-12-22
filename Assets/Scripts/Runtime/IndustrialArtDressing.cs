using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SolarMajesty
{
    /// <summary>
    /// SpaceX-industrial look for Blender kit meshes: panelled white hull, carbon black,
    /// graphite, safety orange, cyan sensors, solar cells, stalker hide.
    /// Driven by imported SM_* material names (and renderer/object names as fallback).
    /// </summary>
    public static class IndustrialArtDressing
    {
        private enum Slot
        {
            WhiteHull,
            BlackCarbon,
            Graphite,
            Steel,
            Orange,
            Cyan,
            Glass,
            Solar,
            Canvas,
            DefenseRed,
            StalkerHide,
            MiteHide,
            LeechHide,
            WispHide,
            CreeperHide,
            HopperHide,
            TickHide,
            VisorRed
        }

        // Key = (int)slot, +1000 for the skinned-unit variant (object-space panels, finer scale).
        private static readonly Dictionary<int, Material> Mats = new Dictionary<int, Material>(32);
        private const int UnitVariant = 1000;
        private static Shader _lit;
        private static Shader _hull;
        private static Color _dustColor = new Color(0.55f, 0.34f, 0.20f);
        private static float _dustAmount = 0.24f;

        /// <summary>
        /// Match settled dust to the body so a module reads as standing on this planet. Call before
        /// any dressing; changing bodies rebuilds the library.
        /// </summary>
        public static void BindBody(CelestialBodyProfile body)
        {
            Color next = body != null ? body.GroundLight : new Color(0.55f, 0.34f, 0.20f);
            // Mars sheet is white/black/orange. 0.24 of GroundLight was the wash that
            // turned campus hulls orange in the Play Mode stills.
            float amount = 0.18f;
            if (body != null)
            {
                if (body.Authored(WorldAspect.Props) == CelestialBodyId.Mars) amount = 0.04f;
                else if (body.Authored(WorldAspect.Props) == CelestialBodyId.Europa) amount = 0.12f;
                else if (body.Authored(WorldAspect.Props) == CelestialBodyId.Earth) amount = 0.10f;
            }
            if (_ready && next == _dustColor && Mathf.Approximately(amount, _dustAmount))
                return;

            _dustColor = next;
            _dustAmount = amount;
            Mats.Clear();
            _ready = false;
        }
        private static Texture2D _whiteAlbedo;
        private static Texture2D _whiteNormal;
        private static Texture2D _blackAlbedo;
        private static Texture2D _graphiteAlbedo;
        private static Texture2D _steelAlbedo;
        private static Texture2D _steelNormal;
        private static Texture2D _orangeAlbedo;
        private static Texture2D _solarAlbedo;
        private static Texture2D _canvasAlbedo;
        private static Texture2D _canvasNormal;
        private static Texture2D _dustyMetalAlbedo;
        private static Texture2D _hideAlbedo;
        private static Texture2D _hideNormal;
        private static Texture2D _redAlbedo;
        private static bool _ready;

        public static void Apply(GameObject root)
        {
            if (root == null) return;
            EnsureLibrary();
            if (_lit == null) return;

            var renderers = root.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                var rend = renderers[i];
                if (rend == null || ShouldSkip(rend)) continue;

                var src = rend.sharedMaterials;
                // Rigged units move: world-space panel lines would swim across them, so skinned
                // renderers get an object-space variant with a finer panel grid.
                bool unit = rend is SkinnedMeshRenderer;
                if (src == null || src.Length == 0)
                {
                    rend.sharedMaterial = Get(Slot.WhiteHull, unit);
                    continue;
                }

                // Fauna v2 authors two slots (body atlas + shared glow). GuessSlot would
                // remap GlowAccent ("accent") onto the orange library and wipe the atlas.
                bool anyOther = false;
                for (int m = 0; m < src.Length; m++)
                {
                    if (!IsAuthoredArtMaterial(src[m]))
                        anyOther = true;
                }

                if (anyOther)
                {
                    var next = new Material[src.Length];
                    for (int m = 0; m < src.Length; m++)
                    {
                        next[m] = IsAuthoredArtMaterial(src[m])
                            ? src[m]
                            : Get(GuessSlot(rend, src[m]), unit);
                    }
                    rend.sharedMaterials = next;
                }

                rend.shadowCastingMode = ShadowCastingMode.On;
                rend.receiveShadows = true;
            }
        }

        /// <summary>
        /// Materials Apply must keep: fauna v2 art, civ-castle slot materials
        /// (<see cref="CivCastleLoader.MaterialPrefix"/>), and team stripes
        /// (<see cref="CivTeamStripe.MaterialPrefix"/>). Those already carry the civ colour.
        /// </summary>
        public static bool IsAuthoredArtMaterial(Material mat) =>
            IsFaunaArtMaterial(mat) || IsCivColourMaterial(mat);

        /// <summary>
        /// Castle slot materials and team stripes. Apply must not remap them onto the orange library:
        /// they already carry the civ colour.
        /// </summary>
        public static bool IsCivColourMaterial(Material mat) =>
            mat != null &&
            (mat.name.StartsWith(CivCastleLoader.MaterialPrefix, System.StringComparison.Ordinal) ||
             mat.name.StartsWith(CivTeamStripe.MaterialPrefix, System.StringComparison.Ordinal));

        /// <summary>Authored fauna v2 atlas or shared glow. Apply must not replace these.</summary>
        public static bool IsFaunaArtMaterial(Material mat) =>
            mat != null && mat.name.StartsWith("SM_Art_Fauna");

        /// <summary>Shared orange glow accent. Tint must not write a new emission colour onto it.</summary>
        public static bool IsFaunaGlowMaterial(Material mat)
        {
            if (!IsFaunaArtMaterial(mat)) return false;
            return mat.name.IndexOf("Glow", System.StringComparison.Ordinal) >= 0;
        }

        public static bool HasArt(GameObject root)
        {
            if (root == null) return false;
            var rends = root.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < rends.Length; i++)
            {
                var rend = rends[i];
                if (rend == null) continue;
                var mats = rend.sharedMaterials;
                if (mats == null) continue;
                for (int m = 0; m < mats.Length; m++)
                {
                    var mat = mats[m];
                    if (mat != null && mat.name.StartsWith("SM_Art_"))
                        return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Overlay via MPB. URP _BaseColor in a property block replaces albedo, so white
        /// (or ClearTintOverlay) must drop the block rather than stamp Color.white.
        /// </summary>
        public static void SetTintOverlay(GameObject root, Color multiply)
        {
            if (root == null) return;
            if (multiply == Color.white)
            {
                ClearTintOverlay(root);
                return;
            }

            var block = new MaterialPropertyBlock();
            var rends = root.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < rends.Length; i++)
            {
                var rend = rends[i];
                if (rend == null || ShouldSkip(rend)) continue;
                var mats = rend.sharedMaterials;
                int count = mats != null ? mats.Length : 0;
                bool indexed = count > 1;
                if (!indexed && count == 1)
                    indexed = IsFaunaGlowMaterial(mats[0]);
                if (!indexed)
                {
                    rend.GetPropertyBlock(block);
                    block.SetColor("_BaseColor", multiply);
                    rend.SetPropertyBlock(block);
                    continue;
                }

                // Per slot: a renderer-level block would tint the glow albedo on every submesh.
                rend.SetPropertyBlock(null);
                for (int m = 0; m < count; m++)
                {
                    var mat = mats[m];
                    if (IsFaunaGlowMaterial(mat))
                    {
                        var glow = new MaterialPropertyBlock();
                        DimGlowEmission(glow, mat, multiply.maxColorComponent);
                        rend.SetPropertyBlock(glow, m);
                        continue;
                    }

                    var tint = new MaterialPropertyBlock();
                    tint.SetColor("_BaseColor", multiply);
                    rend.SetPropertyBlock(tint, m);
                }
            }
        }

        /// <summary>
        /// Darken authored glow by scaling its emission. Never assigns the tint colour
        /// (that would repaint the shared orange accent).
        /// </summary>
        private static void DimGlowEmission(MaterialPropertyBlock block, Material mat, float scale)
        {
            if (block == null || mat == null || !mat.HasProperty("_EmissionColor")) return;
            float s = Mathf.Clamp01(scale);
            block.SetColor("_EmissionColor", mat.GetColor("_EmissionColor") * s);
        }

        public static void ClearTintOverlay(GameObject root)
        {
            if (root == null) return;
            var rends = root.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < rends.Length; i++)
            {
                var rend = rends[i];
                if (rend == null || ShouldSkip(rend)) continue;
                rend.SetPropertyBlock(null);
                var mats = rend.sharedMaterials;
                int count = mats != null ? mats.Length : 0;
                for (int m = 0; m < count; m++)
                    rend.SetPropertyBlock(null, m);
            }
        }

        private static Shader _urpLit;

        /// <summary>
        /// Per-instance tint via a property block, so shared assets (including SM_Art_Fauna
        /// atlases and the glow accent) stay untouched. A bare CreatePrimitive still carries
        /// the built-in Standard material, which a URP player build draws magenta. That swap
        /// is a new Lit material assigned through sharedMaterials, and only while playing:
        /// renderer.material / materials instantiate and log an error in edit mode, and the
        /// singular setter collapses extra slots.
        /// </summary>
        public static void SetUrpColor(Renderer rend, Color c)
        {
            if (rend == null) return;
            var shared = rend.sharedMaterials;
            if (Application.isPlaying)
                shared = EnsurePlayModeUrpCopies(rend, shared, c);

            int count = shared != null ? shared.Length : 0;
            if (count == 1 && IsFaunaGlowMaterial(shared[0]))
                return;

            ApplyTintBlock(rend, shared, c);
        }

        /// <summary>
        /// Replace non-URP, non-fauna slots with a Lit instance. Fauna art is never copied.
        /// </summary>
        private static Material[] EnsurePlayModeUrpCopies(Renderer rend, Material[] shared, Color c)
        {
            int count = shared != null ? shared.Length : 0;
            if (count == 0)
            {
                var created = CreateUrpTintMaterial(c);
                if (created == null) return shared;
                rend.sharedMaterials = new[] { created };
                return rend.sharedMaterials;
            }

            bool dirty = false;
            var next = new Material[count];
            for (int i = 0; i < count; i++)
            {
                var mat = shared[i];
                if (mat != null && !IsFaunaArtMaterial(mat) && !IsUrpTintReady(mat))
                {
                    var created = CreateUrpTintMaterial(c);
                    if (created != null)
                    {
                        next[i] = created;
                        dirty = true;
                        continue;
                    }
                }
                next[i] = mat;
            }

            if (!dirty) return shared;
            rend.sharedMaterials = next;
            return next;
        }

        private static void ApplyTintBlock(Renderer rend, Material[] shared, Color c)
        {
            int count = shared != null ? shared.Length : 0;
            if (count <= 1)
            {
                var block = new MaterialPropertyBlock();
                rend.GetPropertyBlock(block);
                WriteTint(block, c);
                rend.SetPropertyBlock(block);
                return;
            }

            // Per slot. A renderer-level block would tint the glow submesh as well.
            for (int i = 0; i < count; i++)
            {
                if (IsFaunaGlowMaterial(shared[i]))
                    continue;
                var block = new MaterialPropertyBlock();
                rend.GetPropertyBlock(block, i);
                WriteTint(block, c);
                rend.SetPropertyBlock(block, i);
            }
        }

        private static void WriteTint(MaterialPropertyBlock block, Color c)
        {
            block.SetColor("_BaseColor", c);
            block.SetColor("_Color", c);
        }

        private static bool IsUrpTintReady(Material mat)
        {
            string shader = mat != null && mat.shader != null ? mat.shader.name : "";
            return shader.StartsWith("Universal Render Pipeline", System.StringComparison.Ordinal) ||
                   shader.StartsWith("SolarMajesty", System.StringComparison.Ordinal) ||
                   shader.StartsWith("Sprites", System.StringComparison.Ordinal);
        }

        private static Material CreateUrpTintMaterial(Color c)
        {
            _urpLit ??= Shader.Find("Universal Render Pipeline/Lit")
                        ?? Shader.Find("Universal Render Pipeline/Simple Lit");
            if (_urpLit == null) return null;
            var mat = new Material(_urpLit) { name = "SM_UrpTint" };
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.3f);
            PaintAlbedo(mat, c);
            return mat;
        }

        private static void PaintAlbedo(Material mat, Color c)
        {
            if (mat == null || IsFaunaGlowMaterial(mat)) return;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
            if (mat.HasProperty("_Color")) mat.color = c;
        }

        /// <summary>Paint a Dress_ primitive; IndustrialArtDressing.Apply skips Dress_ names.</summary>
        public static void Tint(GameObject go, Color c, float smooth = 0.28f, Color emission = default)
        {
            if (go == null) return;
            var rend = go.GetComponent<Renderer>();
            if (rend == null) return;
            if (_lit == null)
            {
                _lit = Shader.Find("Universal Render Pipeline/Lit")
                       ?? Shader.Find("Universal Render Pipeline/Simple Lit")
                       ?? Shader.Find("Sprites/Default");
            }
            if (_lit == null) return;
            var mat = new Material(_lit) { name = "SM_Dress_" + go.name };
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
            if (mat.HasProperty("_Color")) mat.color = c;
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smooth);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0.08f);
            if (emission.maxColorComponent > 0.01f && mat.HasProperty("_EmissionColor"))
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", emission);
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            rend.sharedMaterial = mat;
        }

        private static bool ShouldSkip(Renderer rend)
        {
            string n = rend.name;
            if (n.Contains("SelectRing") || n.Contains("StatusOrb") || n.Contains("Label"))
                return true;
            if (n.Contains("Vfx") || n.StartsWith("Dress_") || n.Contains("YieldLabel"))
                return true;
            if (n.Contains("GroundPlane") || n.Contains("HorizonSkirt") ||
                n.Contains("HorizonDeepFloor") || n.Contains("Footprint"))
                return true;
            Transform t = rend.transform;
            while (t != null)
            {
                if (t.name.StartsWith("Ghost") || t.name.Contains("SelectProxy"))
                    return false;
                if (t.name.Contains("StatusOrb") || t.name == "SelectRing")
                    return true;
                t = t.parent;
            }
            return false;
        }

        private static Slot GuessSlot(Renderer rend, Material src)
        {
            // Prefer imported SM_* slot names so joined FBX submeshes keep hull vs trim vs accent.
            bool fromMat = TryFromToken(src != null ? src.name : null, out Slot slot);
            if (!fromMat)
                TryFromToken(rend.name, out slot);

            // Fauna sit under GameLoop, so transform.root is the scene root — walk parents
            // for the agent name. Copilot3D / joined FBX often ships a single SM_White slot;
            // campus WhiteHull is warm cream. Remap White/dust to the kind hide, but keep
            // real SM_Cyan / SM_Orange / SM_Graphite / SM_Black accent tokens.
            if (TryFaunaHide(rend.transform, out Slot hide))
            {
                if (fromMat && IsFaunaAccent(slot))
                    return slot;
                return hide;
            }

            string local = rend.name.ToLowerInvariant();
            if (local.Contains("solar") || local.Contains("array"))
                return Slot.Solar;
            if (ContainsAny(local, "canvas", "awning", "tarp", "fabric"))
                return Slot.Canvas;
            return fromMat ? slot : Slot.WhiteHull;
        }

        /// <summary>True when this GameObject name is a fauna agent (not a campus hull).</summary>
        public static bool IsFaunaAgentName(string name) =>
            TryFaunaHideFromName(name, out _);

        /// <summary>Hide palette for a fauna agent name (not campus WhiteHull).</summary>
        private static bool TryFaunaHideFromName(string name, out Slot slot)
        {
            slot = Slot.WhiteHull;
            if (string.IsNullOrEmpty(name)) return false;
            string n = name.ToLowerInvariant();
            if (ContainsAny(n, "junkbot")) { slot = Slot.HopperHide; return true; }
            if (ContainsAny(n, "stalker")) { slot = Slot.StalkerHide; return true; }
            if (ContainsAny(n, "mite")) { slot = Slot.MiteHide; return true; }
            if (ContainsAny(n, "leech")) { slot = Slot.LeechHide; return true; }
            if (ContainsAny(n, "wisp")) { slot = Slot.WispHide; return true; }
            if (ContainsAny(n, "creeper")) { slot = Slot.CreeperHide; return true; }
            if (ContainsAny(n, "hopper")) { slot = Slot.HopperHide; return true; }
            if (ContainsAny(n, "tick")) { slot = Slot.TickHide; return true; }
            return false;
        }

        private static bool TryFaunaHide(Transform t, out Slot slot)
        {
            slot = Slot.WhiteHull;
            while (t != null)
            {
                if (t.GetComponent<GameLoop>() != null) return false;
                if (TryFaunaHideFromName(t.name, out slot)) return true;
                t = t.parent;
            }
            return false;
        }

        private static bool TryFromToken(string name, out Slot slot)
        {
            slot = Slot.WhiteHull;
            if (string.IsNullOrEmpty(name)) return false;
            string n = name.ToLowerInvariant();

            if (ContainsAny(n, "sm_visorred")) { slot = Slot.VisorRed; return true; }
            if (ContainsAny(n, "sm_white")) { slot = Slot.WhiteHull; return true; }
            if (ContainsAny(n, "sm_black")) { slot = Slot.BlackCarbon; return true; }
            if (ContainsAny(n, "sm_graphite")) { slot = Slot.Graphite; return true; }
            if (ContainsAny(n, "sm_orange")) { slot = Slot.Orange; return true; }
            if (ContainsAny(n, "sm_steel")) { slot = Slot.Steel; return true; }
            if (ContainsAny(n, "sm_glass")) { slot = Slot.Glass; return true; }
            if (ContainsAny(n, "sm_cyan", "sm_scout", "sm_medic")) { slot = Slot.Cyan; return true; }
            if (ContainsAny(n, "sm_engineer")) { slot = Slot.Orange; return true; }
            if (ContainsAny(n, "sm_defense")) { slot = Slot.DefenseRed; return true; }
            if (ContainsAny(n, "sm_stalker")) { slot = Slot.StalkerHide; return true; }
            if (ContainsAny(n, "sm_mite", "regolithmite")) { slot = Slot.MiteHide; return true; }
            if (ContainsAny(n, "sm_leech", "wattleech")) { slot = Slot.LeechHide; return true; }
            if (ContainsAny(n, "sm_wisp", "icewisp")) { slot = Slot.WispHide; return true; }
            if (ContainsAny(n, "sm_creeper", "soilcreeper")) { slot = Slot.CreeperHide; return true; }
            if (ContainsAny(n, "sm_hopper", "ashhopper")) { slot = Slot.HopperHide; return true; }
            if (ContainsAny(n, "sm_tick", "rocktick")) { slot = Slot.TickHide; return true; }
            // Token SM_Dust only. "dust" would steal DustHopper / DustWisp onto mite hide
            // if Apply runs again after ApplyBodyTune renames the agent.
            if (ContainsAny(n, "sm_dust") &&
                !ContainsAny(n, "hopper", "wisp", "tick", "creeper", "stalker"))
            {
                slot = Slot.MiteHide;
                return true;
            }
            if (ContainsAny(n, "sm_leaf", "sm_trunk", "leaf", "trunk", "bark", "canopy", "tree"))
            {
                // Handled as foliage in EnvironmentMeshCatalog — still map if industrial path hits a tree.
                slot = Slot.CreeperHide; // green-ish stand-in if this path is used
                return true;
            }
            if (ContainsAny(n, "sm_rock", "sm_dune", "boulder"))
            {
                slot = Slot.Graphite;
                return true;
            }
            if (ContainsAny(n, "sm_plant")) { slot = Slot.CreeperHide; return true; }
            if (ContainsAny(n, "sm_ice")) { slot = Slot.Cyan; return true; }
            if (ContainsAny(n, "sm_yellow")) { slot = Slot.Orange; return true; }
            if (ContainsAny(n, "sm_concrete")) { slot = Slot.Graphite; return true; }
            if (ContainsAny(n, "sm_regolith", "sm_crater", "crater")) { slot = Slot.Graphite; return true; }
            if (ContainsAny(n, "sm_canvas", "canvas", "awning", "tarp", "fabric", "tent"))
            { slot = Slot.Canvas; return true; }
            if (ContainsAny(n, "sm_dustymetal", "dustymetal")) { slot = Slot.Steel; return true; }
            if (ContainsAny(n, "sm_solar", "solarcell", "pv_cell")) { slot = Slot.Solar; return true; }

            if (ContainsAny(n, "visor", "eyel", "eyer", "eye")) { slot = Slot.Cyan; return true; }
            if (ContainsAny(n, "beacon", "stripe", "hatch", "hazard", "accent")) { slot = Slot.Orange; return true; }
            if (ContainsAny(n, "band", "skid", "tread", "boot", "spine", "ridge", "leg")) { slot = Slot.BlackCarbon; return true; }
            if (ContainsAny(n, "toolbox", "pack", "vent", "plinth", "bogie")) { slot = Slot.Graphite; return true; }
            if (ContainsAny(n, "shield", "plating", "face")) { slot = Slot.DefenseRed; return true; }
            if (ContainsAny(n, "steel", "antenna")) { slot = Slot.Steel; return true; }
            if (ContainsAny(n, "glass")) { slot = Slot.Glass; return true; }
            if (ContainsAny(n, "solar", "array")) { slot = Slot.Solar; return true; }
            return false;
        }

        private static bool ContainsAny(string blob, params string[] keys)
        {
            for (int i = 0; i < keys.Length; i++)
            {
                if (blob.IndexOf(keys[i], System.StringComparison.Ordinal) >= 0)
                    return true;
            }
            return false;
        }

        private static Material Get(Slot slot, bool unit = false)
        {
            int key = (int)slot + (unit ? UnitVariant : 0);
            if (Mats.TryGetValue(key, out var mat) && mat != null)
                return mat;
            mat = BuildMaterial(slot, unit);
            Mats[key] = mat;
            return mat;
        }

        private static void EnsureLibrary()
        {
            if (_ready && _lit != null) return;
            _lit = Shader.Find("Universal Render Pipeline/Lit")
                   ?? Shader.Find("Universal Render Pipeline/Simple Lit");
            if (_lit == null) return;

            // Procedural panel lines and dust beat a 256px generated tile at isometric distance.
            // Null is fine: every slot falls back to the generated-texture path below.
            _hull = Shader.Find("SolarMajesty/Hull");

            _whiteAlbedo = LoadOrBuild(EnvironmentMeshCatalog.WhiteHullAlbedoPath, () => BuildWhiteHull(256));
            _whiteNormal = LoadOrBuild(EnvironmentMeshCatalog.WhiteHullNormalPath, () => BuildPanelNormal(256, 0.55f));
            _blackAlbedo = BuildCarbon(128);
            _graphiteAlbedo = BuildBrushed(128, new Color(0.18f, 0.19f, 0.21f), new Color(0.32f, 0.33f, 0.35f));
            _steelAlbedo = LoadOrBuild(EnvironmentMeshCatalog.SteelAlbedoPath, () =>
                LoadOrBuild(EnvironmentMeshCatalog.DustyMetalAlbedoPath, () =>
                    BuildBrushed(128, new Color(0.42f, 0.44f, 0.47f), new Color(0.62f, 0.64f, 0.67f))));
            _steelNormal = Resources.Load<Texture2D>(EnvironmentMeshCatalog.SteelNormalPath);
            _orangeAlbedo = BuildHazard(128);
            _solarAlbedo = LoadOrBuild(EnvironmentMeshCatalog.SolarAlbedoPath, () => BuildSolar(128));
            _canvasAlbedo = LoadOrBuild(EnvironmentMeshCatalog.CanvasAlbedoPath, () =>
                BuildBrushed(128, new Color(0.72f, 0.62f, 0.42f), new Color(0.88f, 0.78f, 0.56f)));
            _canvasNormal = Resources.Load<Texture2D>(EnvironmentMeshCatalog.CanvasNormalPath);
            _dustyMetalAlbedo = Resources.Load<Texture2D>(EnvironmentMeshCatalog.DustyMetalAlbedoPath);
            _hideAlbedo = BuildHide(128);
            _hideNormal = BuildPebbleNormal(128);
            _redAlbedo = BuildPanelTint(128, new Color(0.72f, 0.16f, 0.14f), new Color(0.42f, 0.08f, 0.08f));
            _ready = true;
        }

        /// <summary>Authored cyan/orange/graphite/black (and glass) stay as accents on fauna.</summary>
        private static bool IsFaunaAccent(Slot slot)
        {
            switch (slot)
            {
                case Slot.Cyan:
                case Slot.Orange:
                case Slot.Graphite:
                case Slot.BlackCarbon:
                case Slot.Glass:
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>Slots that are structural hull surfaces and benefit from procedural panelling.</summary>
        private static bool UsesHullShader(Slot slot)
        {
            switch (slot)
            {
                case Slot.WhiteHull:
                case Slot.BlackCarbon:
                case Slot.Graphite:
                case Slot.Steel:
                case Slot.Orange:
                case Slot.DefenseRed:
                case Slot.MiteHide:
                case Slot.HopperHide:
                case Slot.TickHide:
                case Slot.CreeperHide:
                case Slot.LeechHide:
                case Slot.StalkerHide:
                    return true;
                default:
                    return false;
            }
        }

        private static Material BuildHullMaterial(Slot slot, bool unit = false)
        {
            var mat = new Material(_hull) { name = "SM_Art_" + slot + (unit ? "_Unit" : "") };

            Color baseColor;
            float metallic;
            float smooth;
            float panelScale;
            float dust = _dustAmount;
            Color emission = Color.black;

            switch (slot)
            {
                case Slot.BlackCarbon:
                    // Charcoal, not pure black: concept bands sit ~70/66/62 lit.
                    // 0.22 rendered ~11/7/6 through SM_Hull + ACES toe; needs mid-grey albedo.
                    baseColor = new Color(0.42f, 0.40f, 0.38f);
                    metallic = 0.10f; smooth = 0.26f; panelScale = 0.85f;
                    dust *= 0.8f;
                    break;
                case Slot.Graphite:
                    baseColor = new Color(0.26f, 0.27f, 0.29f);
                    metallic = 0.48f; smooth = 0.34f; panelScale = 0.75f;
                    break;
                case Slot.Steel:
                    baseColor = new Color(0.54f, 0.56f, 0.59f);
                    metallic = 0.74f; smooth = 0.56f; panelScale = 0.6f;
                    break;
                case Slot.Orange:
                    baseColor = new Color(0.92f, 0.42f, 0.08f);
                    metallic = 0.06f; smooth = 0.42f; panelScale = 0.5f;
                    emission = new Color(0.55f, 0.16f, 0.02f);
                    dust *= 0.7f;
                    break;
                case Slot.DefenseRed:
                    baseColor = new Color(0.66f, 0.15f, 0.13f);
                    metallic = 0.12f; smooth = 0.38f; panelScale = 0.7f;
                    break;
                case Slot.MiteHide:
                    // Imagine dust-brown carapace (not campus cream, not dark leather hide).
                    baseColor = new Color(0.70f, 0.60f, 0.46f);
                    metallic = 0.05f; smooth = 0.20f; panelScale = 1.15f;
                    dust *= 1.15f;
                    break;
                case Slot.HopperHide:
                    baseColor = new Color(0.32f, 0.30f, 0.28f);
                    metallic = 0.22f; smooth = 0.28f; panelScale = 0.9f;
                    break;
                case Slot.TickHide:
                    baseColor = new Color(0.28f, 0.24f, 0.20f);
                    metallic = 0.18f; smooth = 0.22f; panelScale = 1.05f;
                    break;
                case Slot.CreeperHide:
                    baseColor = new Color(0.30f, 0.36f, 0.18f);
                    metallic = 0.06f; smooth = 0.20f; panelScale = 1.1f;
                    break;
                case Slot.LeechHide:
                    baseColor = new Color(0.82f, 0.86f, 0.90f);
                    metallic = 0.04f; smooth = 0.48f; panelScale = 0.55f;
                    emission = new Color(0.04f, 0.14f, 0.18f);
                    dust *= 0.4f;
                    break;
                case Slot.StalkerHide:
                    baseColor = new Color(0.16f, 0.13f, 0.12f);
                    metallic = 0.08f; smooth = 0.16f; panelScale = 1.2f;
                    break;
                default: // WhiteHull — warm cream (concept whites R-B ~ +50), not cool white.
                    // Kept under ~0.88 so sun-facing facets do not clip through ACES to neutral.
                    // Sun-up faces see ~1.6x light; 0.90 albedo clipped through ACES to
                    // neutral 233/232/213, 0.60 fell to tan 198/171/130. Calibrated for ~226/206/170.
                    baseColor = new Color(0.82f, 0.68f, 0.55f);
                    // Matte: glossy whites mirrored the sky zenith and read cool/cyan.
                    metallic = 0.03f; smooth = 0.18f; panelScale = 1.0f;
                    break;
            }

            mat.SetColor("_BaseColor", baseColor);
            mat.SetFloat("_Metallic", metallic);
            mat.SetFloat("_Smoothness", smooth);
            if (unit)
            {
                // ~2 m heroes: 0.3x panels so plates read at isometric range, pinned to the rig.
                panelScale *= 0.32f;
                mat.SetFloat("_PanelSpace", 1f);
            }
            mat.SetFloat("_PanelScale", panelScale);
            mat.SetFloat("_PanelWidth", unit ? 0.035f : 0.020f);
            mat.SetFloat("_PanelDarken", slot == Slot.WhiteHull ? 0.38f : 0.30f);
            mat.SetFloat("_PanelBevel", 0.40f);
            mat.SetColor("_WearColor", new Color(0.30f, 0.29f, 0.28f));
            mat.SetFloat("_WearAmount", slot == Slot.Steel ? 0.26f : slot == Slot.WhiteHull ? 0.18f : 0.16f);
            mat.SetFloat("_WearScale", 5.5f);
            mat.SetColor("_DustColor", _dustColor);
            mat.SetFloat("_DustAmount", dust);
            mat.SetFloat("_DustSharpness", 3.6f);

            if (emission.maxColorComponent > 0.01f)
            {
                mat.SetColor("_EmissionColor", emission);
                mat.SetFloat("_EmissionBandWidth", 0f);
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }

            return mat;
        }

        private static Material BuildMaterial(Slot slot, bool unit = false)
        {
            if (_hull != null && UsesHullShader(slot))
                return BuildHullMaterial(slot, unit);

            var mat = new Material(_lit) { name = "SM_Art_" + slot + (unit ? "_Unit" : "") };
            Texture2D albedo = _whiteAlbedo;
            Texture2D normal = _whiteNormal;
            Color tint = Color.white;
            Color emission = Color.black;
            float metallic = 0.12f;
            float smooth = 0.42f;
            Vector2 tile = new Vector2(2.5f, 2.5f);

            switch (slot)
            {
                case Slot.WhiteHull:
                    albedo = _whiteAlbedo;
                    normal = _whiteNormal;
                    metallic = 0.08f;
                    smooth = 0.38f;
                    tile = new Vector2(3f, 3f);
                    break;
                case Slot.BlackCarbon:
                    albedo = _blackAlbedo;
                    normal = _whiteNormal;
                    tint = new Color(0.12f, 0.12f, 0.13f);
                    metallic = 0.35f;
                    smooth = 0.22f;
                    tile = new Vector2(2f, 2f);
                    break;
                case Slot.Graphite:
                    albedo = _graphiteAlbedo;
                    metallic = 0.45f;
                    smooth = 0.32f;
                    break;
                case Slot.Steel:
                    albedo = _steelAlbedo != null ? _steelAlbedo : _dustyMetalAlbedo;
                    normal = _steelNormal != null ? _steelNormal : _whiteNormal;
                    metallic = 0.72f;
                    smooth = 0.55f;
                    tile = new Vector2(1.6f, 1.6f);
                    break;
                case Slot.Orange:
                    albedo = _orangeAlbedo;
                    metallic = 0.06f;
                    smooth = 0.4f;
                    emission = new Color(1.4f, 0.42f, 0.06f);
                    tile = new Vector2(1.5f, 1.5f);
                    break;
                case Slot.Cyan:
                    albedo = _whiteAlbedo;
                    tint = new Color(0.22f, 0.82f, 0.98f);
                    metallic = 0.05f;
                    smooth = 0.72f;
                    emission = new Color(0.35f, 1.6f, 2.2f);
                    tile = new Vector2(1f, 1f);
                    break;
                case Slot.Glass:
                    albedo = _whiteAlbedo;
                    tint = new Color(0.55f, 0.68f, 0.78f);
                    metallic = 0f;
                    smooth = 0.88f;
                    emission = new Color(0.08f, 0.12f, 0.18f);
                    tile = new Vector2(1f, 1f);
                    break;
                case Slot.Solar:
                    albedo = _solarAlbedo;
                    metallic = 0.35f;
                    smooth = 0.62f;
                    emission = new Color(0.10f, 0.28f, 0.85f);
                    tile = new Vector2(4f, 4f);
                    break;
                case Slot.Canvas:
                    albedo = _canvasAlbedo;
                    normal = _canvasNormal != null ? _canvasNormal : _whiteNormal;
                    tint = new Color(0.90f, 0.82f, 0.64f);
                    metallic = 0.02f;
                    smooth = 0.28f;
                    tile = new Vector2(2.2f, 2.2f);
                    break;
                case Slot.DefenseRed:
                    albedo = _redAlbedo;
                    metallic = 0.1f;
                    smooth = 0.36f;
                    emission = new Color(0.35f, 0.04f, 0.02f);
                    tile = new Vector2(2f, 2f);
                    break;
                case Slot.StalkerHide:
                    albedo = _hideAlbedo;
                    normal = _hideNormal;
                    metallic = 0.04f;
                    smooth = 0.14f;
                    tile = new Vector2(2.2f, 2.2f);
                    break;
                case Slot.MiteHide:
                    albedo = _whiteAlbedo;
                    normal = _whiteNormal;
                    // Imagine dust-brown carapace, not campus cream or dark clay hide.
                    tint = new Color(0.70f, 0.60f, 0.46f);
                    metallic = 0.06f;
                    smooth = 0.22f;
                    tile = new Vector2(2.4f, 2.4f);
                    break;
                case Slot.LeechHide:
                    albedo = _whiteAlbedo;
                    // Cool white ray (sheet), not cyan blob / not HAB cream.
                    tint = new Color(0.90f, 0.93f, 0.96f);
                    metallic = 0.04f;
                    smooth = 0.48f;
                    emission = new Color(0.06f, 0.22f, 0.28f);
                    tile = new Vector2(1.4f, 1.4f);
                    break;
                case Slot.WispHide:
                    albedo = _whiteAlbedo;
                    tint = new Color(0.72f, 0.92f, 1f);
                    metallic = 0.04f;
                    smooth = 0.62f;
                    emission = new Color(0.18f, 0.55f, 0.72f);
                    tile = new Vector2(1.2f, 1.2f);
                    break;
                case Slot.CreeperHide:
                    albedo = _graphiteAlbedo;
                    normal = _hideNormal;
                    tint = new Color(0.42f, 0.58f, 0.22f);
                    metallic = 0.05f;
                    smooth = 0.22f;
                    tile = new Vector2(2f, 2f);
                    break;
                case Slot.HopperHide:
                    albedo = _graphiteAlbedo;
                    tint = new Color(0.42f, 0.40f, 0.38f);
                    metallic = 0.18f;
                    smooth = 0.28f;
                    tile = new Vector2(1.8f, 1.8f);
                    break;
                case Slot.TickHide:
                    albedo = _graphiteAlbedo;
                    tint = new Color(0.52f, 0.46f, 0.4f);
                    metallic = 0.28f;
                    smooth = 0.24f;
                    tile = new Vector2(2.2f, 2.2f);
                    break;
                case Slot.VisorRed:
                    // Defense guardian slit visor: hot red glow, the class read at range.
                    albedo = _whiteAlbedo;
                    tint = new Color(0.95f, 0.16f, 0.08f);
                    metallic = 0f;
                    smooth = 0.7f;
                    emission = new Color(2.4f, 0.28f, 0.1f);
                    tile = new Vector2(1f, 1f);
                    break;
            }

            if (mat.HasProperty("_BaseMap"))
            {
                mat.SetTexture("_BaseMap", albedo);
                mat.SetTextureScale("_BaseMap", tile);
            }
            if (mat.HasProperty("_BaseColor"))
                mat.SetColor("_BaseColor", tint);
            if (mat.HasProperty("_BumpMap") && normal != null)
            {
                mat.SetTexture("_BumpMap", normal);
                mat.SetTextureScale("_BumpMap", tile);
                mat.EnableKeyword("_NORMALMAP");
            }
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smooth);

            if (emission.maxColorComponent > 0.01f && mat.HasProperty("_EmissionColor"))
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", emission);
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }

            return mat;
        }

        private static Texture2D BuildWhiteHull(int size)
        {
            var tex = NewTex(size, "SM_Art_WhiteHull");
            var px = new Color[size * size];
            Color shell = new Color(0.99f, 0.99f, 1f);
            Color seam = new Color(0.22f, 0.23f, 0.25f);
            Color rivet = new Color(0.12f, 0.12f, 0.13f);
            int panel = 16;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float grit = Frac(Mathf.Sin(x * 12.9898f + y * 78.233f) * 43758.5453f);
                float dirt = Mathf.PerlinNoise(x * 0.07f, y * 0.07f);
                Color c = shell * (0.97f + grit * 0.04f - dirt * 0.02f);
                bool line = (x % panel) == 0 || (y % panel) == 0;
                if (line) c = Color.Lerp(c, seam, 0.7f);
                int mx = x % panel;
                int my = y % panel;
                if ((mx == 2 || mx == panel - 2) && (my == 2 || my == panel - 2))
                    c = rivet;
                px[y * size + x] = c;
            }
            tex.SetPixels(px);
            tex.Apply(true);
            return tex;
        }

        private static Texture2D BuildPanelNormal(int size, float strength)
        {
            var tex = NewTex(size, "SM_Art_PanelN");
            var px = new Color[size * size];
            int panel = 16;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float hL = PanelH(x - 1, y, panel);
                float hR = PanelH(x + 1, y, panel);
                float hD = PanelH(x, y - 1, panel);
                float hU = PanelH(x, y + 1, panel);
                Vector3 n = new Vector3((hL - hR) * strength, (hD - hU) * strength, 1f).normalized;
                px[y * size + x] = new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1f);
            }
            tex.SetPixels(px);
            tex.Apply(true);
            return tex;
        }

        private static float PanelH(int x, int y, int panel)
        {
            x = (x + 4096) % 256;
            y = (y + 4096) % 256;
            bool line = (x % panel) == 0 || (y % panel) == 0;
            return line ? 0f : 1f;
        }

        private static Texture2D BuildCarbon(int size)
        {
            var tex = NewTex(size, "SM_Art_Carbon");
            var px = new Color[size * size];
            Color a = new Color(0.04f, 0.04f, 0.045f);
            Color b = new Color(0.09f, 0.09f, 0.1f);
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float weave = ((x / 2 + y / 2) % 2) * 0.04f;
                float n = Mathf.PerlinNoise(x * 0.18f, y * 0.18f);
                px[y * size + x] = Color.Lerp(a, b, n) + new Color(weave, weave, weave);
            }
            tex.SetPixels(px);
            tex.Apply(true);
            return tex;
        }

        private static Texture2D BuildBrushed(int size, Color dark, Color light)
        {
            var tex = NewTex(size, "SM_Art_Brushed");
            var px = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float stroke = Mathf.PerlinNoise(x * 0.9f, y * 0.04f);
                float n = Mathf.PerlinNoise(x * 0.05f, y * 0.2f);
                px[y * size + x] = Color.Lerp(dark, light, stroke * 0.65f + n * 0.35f);
            }
            tex.SetPixels(px);
            tex.Apply(true);
            return tex;
        }

        private static Texture2D BuildHazard(int size)
        {
            var tex = NewTex(size, "SM_Art_Hazard");
            var px = new Color[size * size];
            Color hi = new Color(0.96f, 0.42f, 0.08f);
            Color lo = new Color(0.72f, 0.22f, 0.04f);
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float stripe = ((x + y) / 10) % 2 == 0 ? 1f : 0.55f;
                float grit = Frac(Mathf.Sin(x * 3.1f + y * 7.7f) * 43758.5f);
                px[y * size + x] = Color.Lerp(lo, hi, stripe) * (0.92f + grit * 0.1f);
            }
            tex.SetPixels(px);
            tex.Apply(true);
            return tex;
        }

        private static Texture2D BuildSolar(int size)
        {
            var tex = NewTex(size, "SM_Art_Solar");
            var px = new Color[size * size];
            Color cell = new Color(0.08f, 0.12f, 0.22f);
            Color cellB = new Color(0.12f, 0.18f, 0.32f);
            Color bus = new Color(0.55f, 0.58f, 0.62f);
            int cellSize = 16;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                bool grid = (x % cellSize) < 1 || (y % cellSize) < 1;
                float n = Mathf.PerlinNoise(x * 0.2f, y * 0.2f);
                Color c = Color.Lerp(cell, cellB, n);
                if (grid) c = bus;
                else if ((x % cellSize) == cellSize / 2) c = Color.Lerp(c, bus, 0.35f);
                px[y * size + x] = c;
            }
            tex.SetPixels(px);
            tex.Apply(true);
            return tex;
        }

        private static Texture2D BuildHide(int size)
        {
            var tex = NewTex(size, "SM_Art_Hide");
            var px = new Color[size * size];
            Color a = new Color(0.12f, 0.04f, 0.05f);
            Color b = new Color(0.28f, 0.08f, 0.07f);
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float n = Mathf.PerlinNoise(x * 0.22f, y * 0.22f);
                float n2 = Mathf.PerlinNoise(x * 0.7f + 8f, y * 0.7f);
                px[y * size + x] = Color.Lerp(a, b, n * 0.7f + n2 * 0.3f);
            }
            tex.SetPixels(px);
            tex.Apply(true);
            return tex;
        }

        private static Texture2D BuildPebbleNormal(int size)
        {
            var tex = NewTex(size, "SM_Art_HideN");
            var px = new Color[size * size];
            const float s = 0.85f;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float hL = Mathf.PerlinNoise((x - 1) * 0.25f, y * 0.25f);
                float hR = Mathf.PerlinNoise((x + 1) * 0.25f, y * 0.25f);
                float hD = Mathf.PerlinNoise(x * 0.25f, (y - 1) * 0.25f);
                float hU = Mathf.PerlinNoise(x * 0.25f, (y + 1) * 0.25f);
                Vector3 n = new Vector3((hL - hR) * s, (hD - hU) * s, 1f).normalized;
                px[y * size + x] = new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1f);
            }
            tex.SetPixels(px);
            tex.Apply(true);
            return tex;
        }

        private static Texture2D BuildPanelTint(int size, Color hi, Color lo)
        {
            var tex = NewTex(size, "SM_Art_TintPanel");
            var px = new Color[size * size];
            int panel = 16;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float grit = Frac(Mathf.Sin(x * 9.1f + y * 4.7f) * 43758.5f);
                Color c = Color.Lerp(lo, hi, 0.55f + grit * 0.2f);
                if ((x % panel) == 0 || (y % panel) == 0)
                    c = Color.Lerp(c, Color.black, 0.45f);
                px[y * size + x] = c;
            }
            tex.SetPixels(px);
            tex.Apply(true);
            return tex;
        }

        private static Texture2D NewTex(int size, string name)
        {
            return new Texture2D(size, size, TextureFormat.RGBA32, true)
            {
                name = name,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Repeat
            };
        }

        private static Texture2D LoadOrBuild(string resourcesPath, System.Func<Texture2D> build)
        {
            var authored = Resources.Load<Texture2D>(resourcesPath);
            if (authored != null)
            {
                authored.wrapMode = TextureWrapMode.Repeat;
                authored.filterMode = FilterMode.Bilinear;
                return authored;
            }

            return build != null ? build() : null;
        }

        private static float Frac(float v) => v - Mathf.Floor(v);
    }
}
