using UnityEngine;

namespace SolarMajesty
{
    /// <summary>
    /// Player posts / adjusts bounty flags only. Never commands specialists.
    /// F1 Explore · F2 ClearThreat · F3 Build · F4 Extract · F5 Defend · I Research Site · O Outpost · U Terraform
    /// Runs after <see cref="GameLoop"/> so a click that selects a pole is consumed before this posts.
    /// </summary>
    [DefaultExecutionOrder(10)]
    public class FlagPlacementInput : MonoBehaviour
    {
        [SerializeField] private FlagData exploreFlag;
        [SerializeField] private FlagData clearThreatFlag;
        [SerializeField] private FlagData buildFlag;
        [SerializeField] private FlagData extractFlag;
        [SerializeField] private FlagData defendFlag;
        [SerializeField] private FlagData researchSiteFlag;
        [SerializeField] private FlagData outpostFlag;
        [SerializeField] private FlagData terraformFlag;
        [SerializeField] private float bounty = 50f;
        [SerializeField] private float bountyStep = 15f;
        // The place click, not a hotkey: mouse buttons stay out of InputBindings. No scene sets it
        // (GameLoop adds this component at runtime), so it is always Mouse0 in the shipped game.
        [SerializeField] private KeyCode placeKey = KeyCode.Mouse0;
        [SerializeField] private bool enabledPlacement = true;

        private FlagManager _flags;
        private IsoGrid _grid;
        private IsometricCameraController _cam;
        private FlagData _selected;
        private Transform _markerRoot;
        private GameLoop _loop;

        public float Bounty => bounty;
        public FlagData SelectedFlag => _selected;

        /// <summary>The number the flag panel prints. A selected pole shows that pole; otherwise the next post.</summary>
        public int ShownBounty => FlagBountySync.PanelAmount(SelectedPosted, bounty, _selected);

        /// <summary>A posted pole is already paid for. The next post is red when the treasury cannot cover it.</summary>
        public bool ShownBountyAffordable => HasSelectedPosted || CanAffordSelectedBounty();

        private FlagHandle _posted;
        private float _bountyHintAt;

        /// <summary>The pole the player clicked. +/- edits this bounty. Null when none is selected.</summary>
        public FlagHandle SelectedPosted
        {
            get
            {
                if (_posted != null && (_flags == null || !_flags.TryGet(_posted.RuntimeId, out _)))
                {
                    _posted = null;
                    ApplyMarkerSelection(null);
                }
                return _posted;
            }
        }

        public bool HasSelectedPosted => SelectedPosted != null;

        public void SelectPosted(FlagHandle handle)
        {
            if (handle == null || _flags == null || !_flags.TryGet(handle.RuntimeId, out _))
            {
                ClearPostedSelection();
                return;
            }

            bool changed = !ReferenceEquals(_posted, handle);
            float before = handle.CurrentBounty;
            FlagBountySync.AdoptReserved(handle);
            if (!Mathf.Approximately(before, handle.CurrentBounty))
                _loop?.RefreshFlagInterest();
            _posted = handle;
            ApplyMarkerSelection(handle);
            if (!changed) return;
            string name = handle.Data != null && !string.IsNullOrEmpty(handle.Data.displayName)
                ? handle.Data.displayName
                : "Flag";
            Debug.Log($"[Flags] Selected existing {name} — no new flag, no escrow.");
        }

        public void ClearPostedSelection()
        {
            if (_posted == null) return;
            _posted = null;
            ApplyMarkerSelection(null);
        }

        /// <summary>
        /// Written orders for the next flag posted (HUD text box). Parsed once at post time into
        /// <see cref="FlagHandle.Orders"/>, then cleared so they do not leak onto later flags.
        /// </summary>
        public string PendingOrders
        {
            get => _pendingOrders;
            set
            {
                value ??= "";
                if (value == _pendingOrders) return;
                _pendingOrders = value;
                _pendingParsed = string.IsNullOrWhiteSpace(value) ? null : FlagOrdersParser.Parse(value);
            }
        }

        /// <summary>Read-back of <see cref="PendingOrders"/> ("L9+ · no scouts"), empty if not understood.</summary>
        public string PendingOrdersSummary => _pendingParsed != null ? _pendingParsed.Summary() : "";

        private string _pendingOrders = "";
        private FlagOrders _pendingParsed;
        public FlagData ExploreFlag => exploreFlag;
        public FlagData ClearThreatFlag => clearThreatFlag;
        public FlagData BuildFlag => buildFlag;
        public FlagData ExtractFlag => extractFlag;
        public FlagData DefendFlag => defendFlag;
        public FlagData ResearchSiteFlag => researchSiteFlag;
        public FlagData OutpostFlag => outpostFlag;
        public FlagData TerraformFlag => terraformFlag;

        public bool EnabledPlacement
        {
            get => enabledPlacement;
            set => enabledPlacement = value;
        }

        public void SelectFlag(FlagData data)
        {
            if (data == null) return;
            Select(data);
            enabledPlacement = true;
        }

        /// <summary>
        /// − / + on the flag panel and the +/− keys. A selected pole steps that bounty through
        /// the treasury. With the flag tool armed and nothing selected, this only sets the next
        /// post. With nothing selected and the tool closed, it does nothing.
        /// </summary>
        public void NudgeBounty(float delta)
        {
            var selected = SelectedPosted;
            string noTarget = FirstHourHints.BountyKeyHint(selected != null, enabledPlacement);
            if (noTarget != null && _loop != null && Time.unscaledTime >= _bountyHintAt)
            {
                // Pressing + with nothing selected used to do nothing at all.
                _bountyHintAt = Time.unscaledTime + 4f;
                _loop.LogOverseer(noTarget);
            }
            // A posted flag's bounty is colony state, so the change goes through the command queue.
            // The next-post bounty is only a panel value and stays local.
            if (selected != null && _loop != null && selected.RuntimeId is int id)
            {
                _loop.Commands.Enqueue(OverseerCommand.StepBounty(id, delta));
                return;
            }
            ApplyBountyStep(selected, delta);
        }

        /// <summary>Command executor: step <paramref name="selected"/>, or the next-post bounty when it is null.</summary>
        public void ApplyBountyStep(FlagHandle selected, float delta)
        {
            float before = selected != null ? selected.CurrentBounty : 0f;
            int escrowBefore = selected != null ? selected.EscrowMetals : 0;
            float pending = bounty;
            FlagBountySync.Apply(
                _flags,
                _loop != null ? _loop.Economy : null,
                selected,
                enabledPlacement,
                ref pending,
                _selected,
                delta,
                out bool treasuryShort);
            bounty = pending;
            if (treasuryShort)
                _loop?.LogOverseer(Loc.S("Not enough EU to raise that bounty."));

            if (selected == null || Mathf.Approximately(selected.CurrentBounty, before))
                return;
            _loop?.Stats.NoteBounty(Mathf.RoundToInt(selected.CurrentBounty));
            _loop?.RefreshFlagInterest();
            string kind = selected.Data != null ? selected.Data.flagType.ToString() : "Flag";
            PlaytestTelemetry.RecordFlagBounty(kind, before, selected.CurrentBounty, selected.InterestCount);
            Debug.Log(
                $"[Flags] {kind} bounty {before:N0} EU -> {selected.CurrentBounty:N0} EU " +
                $"escrow {escrowBefore} -> {selected.EscrowMetals} EU");
        }

        /// <summary>Programmatic post (Phase 5E attractor) with marker + SFX.</summary>
        public FlagHandle PostFlagAt(FlagData data, Vector3 world, float bountyAmount)
        {
            if (_flags == null || data == null) return null;
            FlagData prev = _selected;
            _selected = data;
            FlagHandle handle = TryPost(data, world, bountyAmount, _pendingOrders);
            _selected = prev;
            return handle;
        }

        /// <summary>Command executor for a player post: the post, its marker and the selection change.</summary>
        public FlagHandle ExecutePost(FlagType type, Vector3 world, float bountyAmount, string orders)
        {
            FlagData data = FlagFor(type);
            if (_flags == null || data == null) return null;
            FlagData prev = _selected;
            _selected = data; // SpawnMarker reads the selected flag's prefab
            FlagHandle handle = TryPost(data, world, bountyAmount, orders);
            _selected = prev;
            if (handle == null)
            {
                Debug.Log("[Flags] Cannot post — not enough metals in the stockpile.");
                // The click used to fail silently; say why and log it for the playtest report.
                int cost = FlagBountySync.PostCost(data, bountyAmount);
                _loop?.LogOverseer(FirstHourHints.PostRefused(data.displayName, cost));
                PlaytestTelemetry.RecordFlagPostFailed(data.flagType.ToString(), cost, "treasury");
            }
            else
                ClearPostedSelection();
            return handle;
        }

        /// <summary>Palette lookup by type, for save restore.</summary>
        public FlagData FlagFor(FlagType type)
        {
            switch (type)
            {
                case FlagType.Explore: return exploreFlag;
                case FlagType.ClearThreat: return clearThreatFlag;
                case FlagType.Build: return buildFlag;
                case FlagType.Extract: return extractFlag;
                case FlagType.DefendArea: return defendFlag;
                case FlagType.ResearchSite: return researchSiteFlag;
                case FlagType.EstablishOutpost: return outpostFlag;
                case FlagType.Terraform: return terraformFlag;
                default: return null;
            }
        }

        /// <summary>
        /// Re-post a flag from a save with its marker. Deliberately skips escrow: the metals were
        /// already reserved before the save was written, so charging again would double-bill.
        /// Remaining work is applied by <see cref="FlagManager.RestoreProgress"/> after this returns.
        /// </summary>
        public FlagHandle RestoreFlag(
            FlagData data, Vector3 world, float bountyAmount, int escrow, FlagOrders orders = null)
        {
            if (_flags == null || data == null) return null;

            FlagData prev = _selected;
            _selected = data;
            FlagHandle handle = _flags.Post(data, world, bountyAmount);
            handle.EscrowMetals = escrow;
            FlagBountySync.AdoptReserved(handle);
            if (orders != null && !string.IsNullOrWhiteSpace(orders.text))
                handle.Orders = orders; // restored verbatim — never re-parsed or re-asked
            if (_loop != null)
                handle.Risk = Mathf.Clamp01(data.baseRisk + _loop.LocalThreatAt(world) * 0.5f);
            SpawnMarker(handle, world);
            _selected = prev;
            return handle;
        }

        public bool CanAffordSelectedBounty()
        {
            if (_loop?.Economy == null) return true;
            return _loop.Economy.CanAffordBounty(FlagBountySync.PostCost(_selected, bounty));
        }

        public void Initialize(
            FlagManager flags,
            IsoGrid grid,
            IsometricCameraController cam,
            FlagData explore,
            FlagData clearThreat,
            FlagData build = null,
            FlagData extract = null,
            FlagData defend = null,
            Transform markerRoot = null,
            FlagData researchSite = null,
            FlagData outpost = null,
            FlagData terraform = null)
        {
            _flags = flags;
            _grid = grid;
            _cam = cam;
            exploreFlag = explore;
            clearThreatFlag = clearThreat;
            buildFlag = build;
            extractFlag = extract;
            defendFlag = defend;
            researchSiteFlag = researchSite;
            outpostFlag = outpost;
            terraformFlag = terraform;
            _selected = exploreFlag != null ? exploreFlag : clearThreatFlag;
            _markerRoot = markerRoot;
            _loop = GetComponent<GameLoop>();
            bounty = _selected != null ? _selected.defaultBounty : 50f;
        }

        private void Update()
        {
            if (_flags == null) return;
            if (_loop != null && !_loop.IsPlaying) return;
            if (CameraDirector.BlocksInput) return; // a camera beat owns input

            // +/− edits the selected pole. With the flag tool open and nothing selected, it sets
            // the next post. With nothing selected and the tool closed, it does nothing. Speed is comma / period.
            if (!InputBindings.TextEntryActive)
                HandleBountyKeys();

            if (!enabledPlacement) return;

            // Typing flag orders: no flag hotkeys; mouse placement below still works.
            if (!InputBindings.TextEntryActive)
            {
                if (InputBindings.Down(GameAction.FlagExplore) && exploreFlag != null)
                    Select(exploreFlag);
                if (InputBindings.Down(GameAction.FlagClearThreat) && clearThreatFlag != null)
                    Select(clearThreatFlag);
                if (InputBindings.Down(GameAction.FlagBuild) && buildFlag != null)
                    Select(buildFlag);
                if (InputBindings.Down(GameAction.FlagExtract) && extractFlag != null)
                    Select(extractFlag);
                if (InputBindings.Down(GameAction.FlagDefend) && defendFlag != null)
                    Select(defendFlag);
                if (InputBindings.Down(GameAction.FlagResearchSite) && researchSiteFlag != null)
                    Select(researchSiteFlag);
                if (InputBindings.Down(GameAction.FlagOutpost) && outpostFlag != null)
                    Select(outpostFlag);
                if (InputBindings.Down(GameAction.FlagTerraform) && terraformFlag != null)
                    Select(terraformFlag);
            }

            if (_selected == null) return;
            // Place on release so a held LMB does not also post a flag.
            if (placeKey == KeyCode.Mouse0)
            {
                if (!Input.GetMouseButtonUp(0)) return;
                if (_cam != null && _cam.SuppressWorldClick) return;
                if (_loop != null && _loop.WorldClickUsedBySelection) return;
                // A click on a HUD panel (picking a flag type, pressing ±) is not a map click.
                if (_loop != null && _loop.PointerOverHud) return;
            }
            else if (InputBindings.TextEntryActive || !Input.GetKeyDown(placeKey))
            {
                return;
            }

            if (Input.GetMouseButton(1) || Input.GetMouseButton(2)) return;

            if (!TryGround(out Vector3 world)) return;
            if (_grid != null)
                world = _grid.SnapToCellCenter(world);

            // Clicking a pole, or the floating label above it, selects it. A second post would escrow again.
            FlagHandle rayHit = FlagMarker.ClosestUnderRay(ViewRay());
            if (rayHit == null)
                rayHit = FlagMarker.LabelAtScreen(Input.mousePosition);
            if (FlagClick.Resolve(_flags.Flags, world, rayHit, out FlagHandle existing) ==
                FlagClickAction.SelectExisting)
            {
                SelectPosted(existing);
                return;
            }

            if (_loop != null)
                _loop.Commands.Enqueue(
                    OverseerCommand.PostFlag(_selected.flagType, world, bounty, _pendingOrders));
            else
                ExecutePost(_selected.flagType, world, bounty, _pendingOrders);
        }

        private void AttachOrders(FlagHandle handle, string orders)
        {
            if (string.IsNullOrWhiteSpace(orders)) return;
            handle.Orders = FlagOrdersParser.Parse(orders);
            string read = handle.Orders.Summary();
            _loop?.LogOverseer(string.IsNullOrEmpty(read)
                ? Loc.F("Orders posted: \"{0}\" — not understood; bots will ignore them.", orders)
                : Loc.F("Orders posted: {0}", read));
            if (!handle.Orders.HasRules)
                LayaFlagOrders.TryUnderstand(handle, _loop); // optional local model, async
            // Only the orders this flag used are spent; text typed since then is for the next flag.
            if (orders == _pendingOrders)
                PendingOrders = "";
        }

        private FlagHandle TryPost(FlagData data, Vector3 world, float bountyAmount, string orders)
        {
            if (data == null || _flags == null) return null;

            FlagHandle handle = FlagBountySync.TryPost(
                _flags, _loop != null ? _loop.Economy : null, data, world, bountyAmount);
            if (handle == null) return null;
            int escrow = handle.EscrowMetals;
            if (_loop != null)
                handle.Risk = Mathf.Clamp01(data.baseRisk + _loop.LocalThreatAt(world) * 0.5f);
            if (data.flagType == FlagType.ClearThreat && _loop?.World != null)
            {
                var lair = _loop.World.FindNearestLair(world, OverseerRules.ScoutedDenPostRange);
                if (lair != null && lair.IsScouted)
                    _flags.ScalePostedWork(handle, OverseerRules.ScoutedDenWorkMul);
            }
            AttachOrders(handle, orders);
            SpawnMarker(handle, world);
            DemoAudio.PlayFlagPost(world);
            _loop?.NotifyFlagPosted(handle);
            Debug.Log($"[Flags] Posted {data.flagType} bounty={handle.CurrentBounty:N0} EU escrow={escrow} EU at {world}");
            return handle;
        }

        private void HandleBountyKeys()
        {
            // The keypad + / - twins always work as well as the bindings (InputBindings.Alias).
            bool plus = InputBindings.DownOrAlias(GameAction.BountyUp);
            bool minus = InputBindings.DownOrAlias(GameAction.BountyDown);
            if (!plus && !minus) return;

            float step = Mathf.Max(bountyStep, MajestyEconomy.FlagBountyStep);
            float delta = (plus ? step : 0f) + (minus ? -step : 0f);
            NudgeBounty(delta);
        }

        private Ray ViewRay()
        {
            Camera cam = null;
            if (_cam != null)
                cam = _cam.GetComponent<Camera>();
            if (cam == null)
                cam = Camera.main;
            return cam != null ? cam.ScreenPointToRay(Input.mousePosition) : new Ray(Vector3.zero, Vector3.down);
        }

        private void ApplyMarkerSelection(FlagHandle handle)
        {
            if (_markerRoot == null) return;
            for (int i = 0; i < _markerRoot.childCount; i++)
            {
                var marker = _markerRoot.GetChild(i).GetComponent<FlagMarker>();
                if (marker == null) continue;
                marker.SetSelected(handle != null && ReferenceEquals(marker.Handle, handle));
            }
        }

        private void Select(FlagData data)
        {
            _selected = data;
            bounty = Mathf.Clamp(bounty, data.minBounty, data.maxBounty);
            _loop?.NotifyCatalogPicked();
        }

        private void SpawnMarker(FlagHandle handle, Vector3 world)
        {
            GameObject go;
            if (_selected.prefab != null)
            {
                go = ColonyVisualUtility.InstantiateOriented(_selected.prefab, world, _markerRoot);
            }
            else
            {
                go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                go.transform.SetParent(_markerRoot, true);
                go.transform.position = world + Vector3.up * 0.6f;
                go.transform.localScale = new Vector3(0.45f, 0.6f, 0.45f);
            }

            go.name = $"Flag_{_selected.flagType}_{handle.RuntimeId}";
            var marker = go.GetComponent<FlagMarker>();
            if (marker == null) marker = go.AddComponent<FlagMarker>();
            marker.Bind(handle, _flags);
        }

        private bool TryGround(out Vector3 world)
        {
            if (_cam != null)
                return _cam.TryGetMouseGroundPoint(out world);

            var main = Camera.main;
            if (main == null)
            {
                world = Vector3.zero;
                return false;
            }

            Ray ray = main.ScreenPointToRay(Input.mousePosition);
            var plane = new Plane(Vector3.up, Vector3.zero);
            if (plane.Raycast(ray, out float enter))
            {
                world = ray.GetPoint(enter);
                return true;
            }

            world = Vector3.zero;
            return false;
        }
    }
}
