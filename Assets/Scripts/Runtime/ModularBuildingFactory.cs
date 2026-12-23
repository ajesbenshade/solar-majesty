using System.Collections.Generic;
using UnityEngine;

namespace SolarMajesty
{
    /// <summary>
    /// Unique bilaterally-symmetric building kits sized to their grid footprints.
    /// Each building stands alone — no ports, sleeves or connectors between them.
    /// Phase 4 hero FBX (SM_Hero_*) is preferred; HeroBuildingKits is the procedural fallback.
    /// </summary>
    public static class ModularBuildingFactory
    {
        private static Material _hull;
        private static Color _bodyHull = new Color(0.62f, 0.66f, 0.72f);
        private static CelestialBodyId? _body;
        private static CivModifiers _civ;

        /// <summary>
        /// The colony's civ. The Commons is drawn as its castle (<see cref="CivCastleLoader"/>).
        /// Inn, Guild Hall, HAB, Power and Defense use that civ's mesh when the file has been
        /// dropped (<see cref="CivBuildingLoader"/>). Null or <see cref="CivId.None"/> keeps
        /// today's kits. GameLoop binds it with the civ; editor tools and tests that never bind
        /// get the neutral Commons.
        /// </summary>
        public static void BindCiv(CivModifiers civ) => _civ = civ;

        public static CivId BoundCiv => _civ != null ? _civ.Id : CivId.None;

        /// <summary>The bound civ itself (null before a bind), for buildings that show the home's name.</summary>
        internal static CivModifiers BoundModifiers => _civ;

        /// <summary>Greybox hull tint per body. Hero kits lerp a white shell toward this grade.</summary>
        public static void BindBody(CelestialBodyProfile body)
        {
            _body = body != null ? body.Id : (CelestialBodyId?)null;
            if (body == null)
            {
                _bodyHull = new Color(0.62f, 0.66f, 0.72f);
                return;
            }

            switch (body.Id)
            {
                case CelestialBodyId.Earth:
                    _bodyHull = new Color(0.74f, 0.78f, 0.74f);
                    break;
                case CelestialBodyId.Luna:
                    _bodyHull = new Color(0.68f, 0.70f, 0.72f);
                    break;
                case CelestialBodyId.Mars:
                    // Sheet is white/black/orange. Do not lerp Mars dirt into the hull — but the
                    // white is warm cream (concept ~224/198/175 lit), never cool.
                    _bodyHull = new Color(0.92f, 0.86f, 0.78f);
                    break;
                case CelestialBodyId.Belt:
                    _bodyHull = new Color(0.42f, 0.40f, 0.38f);
                    break;
                case CelestialBodyId.Europa:
                    _bodyHull = new Color(0.62f, 0.78f, 0.86f);
                    break;
                default:
                    _bodyHull = new Color(0.62f, 0.66f, 0.72f);
                    break;
            }
        }

        /// <summary>Hulls fill the footprint.</summary>
        private const float HullFill = 1f;

        public static GameObject Spawn(
            BuildingCategory category,
            Vector3 position,
            Transform parent,
            bool ghost = false)
        {
            int side = ColonyLayout.FootprintSide(category);
            return Spawn(category, position, parent, side, side, ColonyLayout.DefaultCellSize, ghost);
        }

        public static GameObject Spawn(
            BuildingCategory category,
            Vector3 position,
            Transform parent,
            int footprintW,
            int footprintH,
            float cellSize,
            bool ghost = false)
        {
            cellSize = cellSize > 0.1f ? cellSize : ColonyLayout.DefaultCellSize;
            footprintW = Mathf.Max(1, footprintW);
            footprintH = Mathf.Max(1, footprintH);
            float worldW = footprintW * cellSize;
            float worldD = footprintH * cellSize;

            var root = new GameObject(ghost ? $"Ghost_{category}" : $"Mod_{category}");
            if (parent != null)
                root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(position, Quaternion.identity);

            if (!HeroBuildingKits.IsHero(category))
                BuildDeck(root.transform, worldW, worldD);
            BuildCore(root.transform, category, worldW * HullFill, worldD * HullFill);

            ColonyVisualUtility.EnsureUrpMaterials(root);
            // Do not SetTintOverlay here — MPB _BaseColor replaces orange/cyan/carbon
            // and flattens hero kits into greybox hulls. Body grade lives in atmosphere.
            ColonyVisualUtility.SnapToGround(root);
            // Per-world architecture after the snap, so ground berms don't lift the hull.
            if (_body.HasValue)
                PlanetArchitectureDresser.Dress(root, category, _body.Value, worldW, worldD);
            if (ghost)
            {
                StripColliders(root);
                var castle = root.GetComponent<CivCastle>();
                if (castle != null) castle.ShowOnlyLod0();
                var civBuilding = root.GetComponent<CivBuilding>();
                if (civBuilding != null) civBuilding.ShowOnlyLod0();
            }
            else
                BuildingLod.Apply(root); // after dressing, so Dress_Arch parts are in the LODs
            return root;
        }

        private static void BuildCore(Transform root, BuildingCategory cat, float w, float d)
        {
            // Civ mesh first, when the artist has dropped it. A miss keeps the hero kit or the
            // procedural kit below, including the locked procedural HAB and Defense.
            if (CivBuildingLoader.TryBuild(root, cat, _civ))
                return;

            if (TryAttachHeroMesh(root, cat, w, d))
                return;

            switch (cat)
            {
                case BuildingCategory.Habitat:
                    HeroBuildingKits.BuildHabitat(root, w, d, HeroHull());
                    break;
                case BuildingCategory.Commons:
                    // A civ colony draws its castle; the neutral civ keeps the procedural Commons.
                    if (!CivCastleLoader.TryBuild(root, _civ))
                        HeroBuildingKits.BuildCommons(root, w, d, HeroHull());
                    break;
                case BuildingCategory.LandingPad:
                    HeroBuildingKits.BuildLandingPad(root, w, d, HeroHull());
                    break;
                case BuildingCategory.Farm:
                    HeroBuildingKits.BuildWaterExtractor(root, w, d, HeroHull());
                    break;
                case BuildingCategory.Mine:
                    HeroBuildingKits.BuildOreExtractor(root, w, d, HeroHull());
                    break;
                case BuildingCategory.RegolithCamp:
                    HeroBuildingKits.BuildRegolithExtractor(root, w, d, HeroHull());
                    break;
                case BuildingCategory.Power:
                    HeroBuildingKits.BuildSolarField(root, w, d, HeroHull());
                    break;
                case BuildingCategory.Defense:
                    HeroBuildingKits.BuildDefenseBattery(root, w, d, HeroHull());
                    break;
                case BuildingCategory.ScoutWorkshop:
                    HeroBuildingKits.BuildWorkshop(root, w, d, new Color(0.35f, 0.85f, 1f), tall: false);
                    break;
                case BuildingCategory.EngineerWorkshop:
                    HeroBuildingKits.BuildWorkshop(root, w, d, new Color(1f, 0.65f, 0.2f), tall: false);
                    break;
                case BuildingCategory.DefenseWorkshop:
                    HeroBuildingKits.BuildWorkshop(root, w, d, new Color(0.95f, 0.35f, 0.35f), tall: true);
                    break;
                case BuildingCategory.MedicWorkshop:
                    HeroBuildingKits.BuildWorkshop(root, w, d, new Color(0.45f, 0.95f, 0.55f), tall: false);
                    break;
                case BuildingCategory.HarvesterWorkshop:
                    HeroBuildingKits.BuildWorkshop(root, w, d, new Color(0.82f, 0.62f, 0.22f), tall: false);
                    break;
                case BuildingCategory.SurveyorWorkshop:
                    HeroBuildingKits.BuildWorkshop(root, w, d, new Color(0.45f, 0.82f, 0.95f), tall: false);
                    break;
                case BuildingCategory.TerraformerWorkshop:
                    HeroBuildingKits.BuildWorkshop(root, w, d, new Color(0.42f, 0.82f, 0.38f), tall: false);
                    break;
                case BuildingCategory.CourierWorkshop:
                    HeroBuildingKits.BuildWorkshop(root, w, d, new Color(0.95f, 0.72f, 0.28f), tall: false);
                    break;
                case BuildingCategory.GeologistWorkshop:
                    HeroBuildingKits.BuildWorkshop(root, w, d, new Color(0.68f, 0.52f, 0.32f), tall: false);
                    break;
                case BuildingCategory.SentinelWorkshop:
                    HeroBuildingKits.BuildWorkshop(root, w, d, new Color(0.78f, 0.38f, 0.22f), tall: true);
                    break;
                case BuildingCategory.GuildHall:
                    HeroBuildingKits.BuildGuildHall(root, w, d, HeroHull());
                    break;
                case BuildingCategory.Mining:
                    HeroBuildingKits.BuildOpsUnit(root, w, d, HeroHull());
                    break;
                case BuildingCategory.Inn:
                    HeroBuildingKits.BuildInn(root, w, d);
                    break;
                case BuildingCategory.Market:
                    HeroBuildingKits.BuildMarket(root, w, d);
                    break;
                case BuildingCategory.Blacksmith:
                    HeroBuildingKits.BuildBlacksmith(root, w, d);
                    break;
                case BuildingCategory.FobotYard:
                    HeroBuildingKits.BuildFobotYard(root, w, d);
                    break;
                case BuildingCategory.Watchtower:
                    HeroBuildingKits.BuildWatchtower(root, w, d);
                    break;
                case BuildingCategory.AidStation:
                    HeroBuildingKits.BuildAidStation(root, w, d);
                    break;
                case BuildingCategory.Laboratory:
                    HeroBuildingKits.BuildLaboratory(root, w, d, HeroHull());
                    break;
                case BuildingCategory.ClimateLoom:
                    HeroBuildingKits.BuildClimateLoom(root, w, d, HeroHull());
                    break;
                case BuildingCategory.AegisSpire:
                    HeroBuildingKits.BuildAegisSpire(root, w, d, HeroHull());
                    break;
                case BuildingCategory.DeepArchive:
                    HeroBuildingKits.BuildDeepArchive(root, w, d, HeroHull());
                    break;
                default:
                    BuildGenericModule(root, w, d, AccentFor(cat));
                    break;
            }
        }

        private static readonly HashSet<BuildingCategory> AttachedLogged = new HashSet<BuildingCategory>();

        private static bool TryAttachHeroMesh(Transform root, BuildingCategory cat, float w, float d)
        {
            GameObject uniqueMesh = UniqueMeshPrefab(cat);
            if (uniqueMesh == null) return false;

            var wrap = new GameObject("CoreMesh");
            wrap.transform.SetParent(root, false);
            wrap.transform.localPosition = Vector3.zero;
            wrap.transform.localRotation = Quaternion.identity;
            var core = ColonyVisualUtility.InstantiateOriented(uniqueMesh, root.position, wrap.transform);
            if (core == null)
            {
                ColonyVisualUtility.DestroyNow(wrap);
                return false;
            }

            core.name = "Mesh";
            core.transform.localPosition = Vector3.zero;
            SanitizeImportedMesh(wrap);
            var rends = wrap.GetComponentsInChildren<Renderer>(true);
            if (rends == null || rends.Length == 0)
            {
                ColonyVisualUtility.DestroyNow(wrap);
                Debug.LogWarning("[HeroKit] " + cat + " FBX had no renderers — procedural fallback.");
                return false;
            }

            FitToFootprint(wrap, w, d);
            if (AttachedLogged.Add(cat))
                Debug.Log("[HeroKit] Attached " + uniqueMesh.name + " for " + cat + ".");
            return true;
        }

        private static GameObject UniqueMeshPrefab(BuildingCategory cat)
        {
            if (IsProcedural(cat)) return null;
            GameObject hero = BuildingVisualCatalog.LoadHeroKit(cat);
            if (hero != null)
                return hero;
            return cat == BuildingCategory.Mining ? BuildingVisualCatalog.LoadPrefab(cat) : null;
        }

        /// <summary>
        /// True = built by <see cref="HeroBuildingKits"/>; false = the imported SM_Hero_* FBX.
        /// One line per category, grouped by kit family, so art passes on different families
        /// touch different lines.
        /// </summary>
        private static bool IsProcedural(BuildingCategory cat)
        {
            if (ColonyStructure.IsWorkshopCategory(cat)) return true;
            switch (cat)
            {
                // LOCK (Aaron 2026-09-17): Colony Commons is the procedural command-dome
                // citadel in HeroBuildingKits.BuildCommons. Joined Commons FBX (SM_Hero_Commons
                // / SM_CommandDome_CentralHub) bake unused stubs. Do not attach them. Do not
                // restore geodesic lattice.
                // Lifted for civs (civ design doc, section 7): a colony with a civ draws its
                // castle through CivCastleLoader in BuildCore; CivId.None still gets the
                // procedural Commons. The hero-kit FBX path below stays off for the Commons.
                case BuildingCategory.Commons: return true;
                case BuildingCategory.Habitat: return true;
                case BuildingCategory.Power: return true;
                case BuildingCategory.LandingPad: return true;
                case BuildingCategory.Defense: return true;
                case BuildingCategory.Watchtower: return true;
                case BuildingCategory.Market: return true;

                // Extractors
                case BuildingCategory.Farm: return true;
                case BuildingCategory.RegolithCamp: return true;
                case BuildingCategory.Mine: return false;
                case BuildingCategory.Mining: return false;

                // Civic and services
                case BuildingCategory.Laboratory: return true;
                case BuildingCategory.Inn: return false;
                case BuildingCategory.GuildHall: return false;
                case BuildingCategory.Blacksmith: return false;
                case BuildingCategory.FobotYard: return false;
                case BuildingCategory.AidStation: return false;

                // Wonders
                case BuildingCategory.ClimateLoom: return false;
                case BuildingCategory.AegisSpire: return false;
                case BuildingCategory.DeepArchive: return false;

                default: return false;
            }
        }

        private static void SanitizeImportedMesh(GameObject go)
        {
            if (go == null) return;
            foreach (var cam in go.GetComponentsInChildren<Camera>(true))
            {
                if (cam == null || cam.gameObject == go) continue;
                cam.enabled = false;
                ColonyVisualUtility.DestroyNow(cam.gameObject);
            }
            foreach (var light in go.GetComponentsInChildren<Light>(true))
            {
                if (light == null || light.gameObject == go) continue;
                light.enabled = false;
                ColonyVisualUtility.DestroyNow(light.gameObject);
            }
            foreach (var col in go.GetComponentsInChildren<Collider>(true))
                ColonyVisualUtility.DestroyNow(col);
        }

        private static void FitToFootprint(GameObject go, float targetX, float targetZ)
        {
            if (go == null) return;
            var rends = go.GetComponentsInChildren<Renderer>();
            if (rends == null || rends.Length == 0) return;

            Bounds b = default;
            bool any = false;
            for (int i = 0; i < rends.Length; i++)
            {
                var r = rends[i];
                if (r == null || r is ParticleSystemRenderer) continue;
                if (!any)
                {
                    b = r.bounds;
                    any = true;
                }
                else b.Encapsulate(r.bounds);
            }
            if (!any) return;

            // Uniform scale from the tighter axis so cylinder HAB / LAB keep L/D
            // instead of being inflated to a square. Clamp bad import bounds.
            float sx = targetX / Mathf.Max(0.05f, b.size.x);
            float sz = targetZ / Mathf.Max(0.05f, b.size.z);
            float uniform = Mathf.Clamp(Mathf.Min(sx, sz), 0.2f, 6f);
            Vector3 ls = go.transform.localScale;
            go.transform.localScale = new Vector3(ls.x * uniform, ls.y * uniform, ls.z * uniform);
        }

        private static void BuildGenericModule(Transform root, float w, float d, Color accent)
        {
            Part(root, "Hull", PrimitiveType.Cube,
                new Vector3(0f, 1.0f, 0f),
                new Vector3(w, 2.0f, d),
                HullColor());
            Part(root, "Cap_L", PrimitiveType.Cube,
                new Vector3(-w * 0.32f, 2.15f, 0f),
                new Vector3(w * 0.22f, 0.4f, d * 0.8f),
                accent);
            Part(root, "Cap_R", PrimitiveType.Cube,
                new Vector3(w * 0.32f, 2.15f, 0f),
                new Vector3(w * 0.22f, 0.4f, d * 0.8f),
                accent);
        }

        private static void BuildDeck(Transform root, float w, float d)
        {
            Part(root, "Deck", PrimitiveType.Cube,
                new Vector3(0f, 0.08f, 0f),
                new Vector3(w, 0.16f, d),
                new Color(0.82f, 0.48f, 0.18f));
        }

        private static void Part(
            Transform parent,
            string name,
            PrimitiveType type,
            Vector3 localPos,
            Vector3 localScale,
            Color color)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = localScale;
            ApplyColor(go, color);
        }

        private static void ApplyColor(GameObject go, Color color)
        {
            var rend = go.GetComponent<Renderer>();
            if (rend == null) return;
            EnsureMaterials();
            var mat = new Material(_hull);
            if (mat.HasProperty("_BaseColor"))
                mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Color"))
                mat.color = color;
            rend.sharedMaterial = mat;
        }

        private static void EnsureMaterials()
        {
            if (_hull != null) return;
            var sh = Shader.Find("Universal Render Pipeline/Lit")
                     ?? Shader.Find("Universal Render Pipeline/Simple Lit")
                     ?? Shader.Find("Standard");
            if (sh == null) return;
            _hull = new Material(sh) { name = "SM_ModHull" };
        }

        private static Color HullColor() => _bodyHull;
        private static Color HeroHull()
        {
            Color sheet = new Color(0.98f, 0.98f, 0.99f);
            // Mars BindBody is already sheet-white (warm). Other bodies may lean a little.
            float t = _bodyHull.g > 0.85f ? 0f : 0.16f;
            if (_bodyHull.g > 0.85f) return _bodyHull;
            return Color.Lerp(sheet, _bodyHull, t);
        }

        private static Color AccentFor(BuildingCategory cat)
        {
            switch (cat)
            {
                case BuildingCategory.Commons: return new Color(0.85f, 0.72f, 0.35f);
                case BuildingCategory.Farm: return new Color(0.35f, 0.8f, 0.4f);
                case BuildingCategory.Mine: return new Color(0.75f, 0.55f, 0.3f);
                case BuildingCategory.RegolithCamp: return new Color(0.7f, 0.6f, 0.45f);
                case BuildingCategory.Inn: return new Color(0.92f, 0.62f, 0.28f);
                case BuildingCategory.Market: return new Color(0.96f, 0.72f, 0.22f);
                case BuildingCategory.Blacksmith: return new Color(0.72f, 0.55f, 0.32f);
                case BuildingCategory.FobotYard: return new Color(0.55f, 0.62f, 0.58f);
                case BuildingCategory.Watchtower: return new Color(0.96f, 0.42f, 0.18f);
                case BuildingCategory.AidStation: return new Color(0.45f, 0.92f, 0.62f);
                case BuildingCategory.Laboratory: return new Color(0.45f, 0.7f, 1f);
                case BuildingCategory.Power: return new Color(1f, 0.85f, 0.25f);
                case BuildingCategory.GuildHall: return new Color(0.92f, 0.78f, 0.28f);
                case BuildingCategory.HarvesterWorkshop: return new Color(0.82f, 0.62f, 0.22f);
                case BuildingCategory.SurveyorWorkshop: return new Color(0.45f, 0.82f, 0.95f);
                case BuildingCategory.TerraformerWorkshop: return new Color(0.42f, 0.82f, 0.38f);
                case BuildingCategory.CourierWorkshop: return new Color(0.95f, 0.72f, 0.28f);
                case BuildingCategory.GeologistWorkshop: return new Color(0.68f, 0.52f, 0.32f);
                case BuildingCategory.SentinelWorkshop: return new Color(0.78f, 0.38f, 0.22f);
                case BuildingCategory.ClimateLoom: return new Color(0.38f, 0.82f, 0.48f);
                case BuildingCategory.AegisSpire: return new Color(0.45f, 0.72f, 1f);
                case BuildingCategory.DeepArchive: return new Color(0.42f, 0.78f, 0.88f);
                default: return new Color(0.55f, 0.7f, 0.85f);
            }
        }

        private static void StripColliders(GameObject root)
        {
            if (root == null) return;
            foreach (var col in root.GetComponentsInChildren<Collider>())
                ColonyVisualUtility.DestroyNow(col);
        }
    }
}
