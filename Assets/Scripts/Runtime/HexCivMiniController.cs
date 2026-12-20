using System;
using System.Collections;
using System.Collections.Generic;
using HexCivMini.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace HexCivMini.Runtime
{
    public sealed class HexTileMarker : MonoBehaviour
    {
        public HexCoord Coord;
    }

    public sealed class HexCivMiniController : MonoBehaviour
    {
        private readonly SiegeGameEngine _engine = new SiegeGameEngine();
        private readonly Dictionary<HexCoord, GameObject> _tileObjects = new Dictionary<HexCoord, GameObject>();
        private readonly Dictionary<HexCoord, Renderer> _tileTopRenderers = new Dictionary<HexCoord, Renderer>();
        private readonly Dictionary<HexCoord, GameObject> _citadelFlags = new Dictionary<HexCoord, GameObject>();
        private readonly Dictionary<HexCoord, GameObject> _highlightRings = new Dictionary<HexCoord, GameObject>();
        private readonly Dictionary<int, GameObject> _unitObjects = new Dictionary<int, GameObject>();
        private readonly Dictionary<int, Transform> _unitHpFills = new Dictionary<int, Transform>();
        private readonly Dictionary<int, List<Renderer>> _unitBodyRenderers = new Dictionary<int, List<Renderer>>();

        private Camera _cam;
        private Transform _boardRoot;
        private Transform _unitsRoot;
        private Transform _fxRoot;
        private Mesh _hexMesh;
        private ProceduralSfx _sfx;
        private Font _uiFont;

        private Vector3 _boardOriginOffset;
        private Vector3 _baseCamPos = new Vector3(0f, 11.4f, -8.4f);
        private float _shakeTimer;

        private int _selectedUnitId = -1;
        private List<HexCoord> _reachableCache = new List<HexCoord>();
        private List<int> _attackableCache = new List<int>();
        private bool _isGameStarted;
        private bool _isAiBusy;
        private HexCoord? _hoveredCoord;

        // UI refs
        private GameObject _titlePanel;
        private GameObject _hudTopPanel;
        private GameObject _hudBottomPanel;
        private GameObject _outcomePanel;
        private Text _stageText;
        private Text _turnText;
        private Text _citadelText;
        private Text _unitsText;
        private Text _sfxButtonText;
        private Text _selectionText;
        private Text _statusBannerText;
        private Text _outcomeTitleText;
        private Text _outcomeDetailText;
        private Button _nextStageButton;
        private Button _undoButton;

        private void Awake()
        {
            _uiFont = GetBuiltinUiFont();
            SetupCameraAndLighting();
            SetupAudio();
            SetupEventSystem();

            _hexMesh = HexMeshFactory.CreateHexPrismMesh(0.96f, 0.28f);
            _boardRoot = new GameObject("BoardRoot").transform;
            _unitsRoot = new GameObject("UnitsRoot").transform;
            _fxRoot = new GameObject("FxRoot").transform;

            BuildUi();
            StartStageInternal(0, showTitle: true);
        }

        private void Update()
        {
            UpdateCameraShake();
            if (!_isGameStarted)
            {
                if (_titlePanel != null && _titlePanel.activeSelf)
                {
                    if (Input.GetKeyDown(KeyCode.Alpha1)) { OnPlayStageClicked(0); return; }
                    if (Input.GetKeyDown(KeyCode.Alpha2)) { OnPlayStageClicked(1); return; }
                    if (Input.GetKeyDown(KeyCode.Alpha3)) { OnPlayStageClicked(2); return; }
                    if (Input.GetKeyDown(KeyCode.Alpha4)) { OnPlayStageClicked(3); return; }
                    if (Input.GetKeyDown(KeyCode.Alpha5)) { OnPlayStageClicked(4); return; }
                }
                return;
            }
            if (_isAiBusy || _engine.Outcome != GameOutcome.Ongoing) return;

            if (Input.GetKeyDown(KeyCode.R))
            {
                OnRetryClicked();
                return;
            }
            if (Input.GetKeyDown(KeyCode.Z))
            {
                OnUndoMoveClicked();
                return;
            }
            if (Input.GetKeyDown(KeyCode.Tab))
            {
                CycleReadyPlayerUnit();
                return;
            }
            if (Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return))
            {
                OnEndTurnClicked();
                return;
            }

            UpdateHoverRaycast();

            if (Input.GetMouseButtonDown(0))
            {
                if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()) return;
                if (_cam == null) return;
                Ray ray = _cam.ScreenPointToRay(Input.mousePosition);
                if (Physics.Raycast(ray, out RaycastHit hit, 120f))
                {
                    var marker = hit.collider.GetComponentInParent<HexTileMarker>();
                    if (marker != null)
                    {
                        HandleHexClick(marker.Coord);
                    }
                }
            }
        }

        private void SetupCameraAndLighting()
        {
            _cam = Camera.main;
            if (_cam == null)
            {
                var camGo = new GameObject("Main Camera");
                camGo.tag = "MainCamera";
                _cam = camGo.AddComponent<Camera>();
            }
            _cam.clearFlags = CameraClearFlags.SolidColor;
            _cam.backgroundColor = new Color(0.05f, 0.08f, 0.14f, 1f);
            _cam.fieldOfView = 38f;
            _cam.nearClipPlane = 0.3f;
            _cam.farClipPlane = 120f;
            _cam.transform.position = _baseCamPos;
            _cam.transform.LookAt(new Vector3(0f, -0.1f, -0.35f));

            if (FindObjectOfType<Light>() == null)
            {
                var lightGo = new GameObject("Directional Light");
                var light = lightGo.AddComponent<Light>();
                light.type = LightType.Directional;
                light.color = new Color(1f, 0.97f, 0.90f);
                light.intensity = 1.15f;
                light.transform.rotation = Quaternion.Euler(52f, -32f, 0f);
            }
            RenderSettings.ambientLight = new Color(0.45f, 0.50f, 0.58f);
        }

        private void SetupAudio()
        {
            if (FindObjectOfType<AudioListener>() == null && _cam != null)
            {
                _cam.gameObject.AddComponent<AudioListener>();
            }
            var src = gameObject.AddComponent<AudioSource>();
            src.playOnAwake = false;
            _sfx = new ProceduralSfx(src);
        }

        private static void SetupEventSystem()
        {
            if (FindObjectOfType<EventSystem>() == null)
            {
                new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
            }
        }

        private static Font GetBuiltinUiFont()
        {
            Font f = null;
            try { f = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); } catch { }
            if (f == null) { try { f = Resources.GetBuiltinResource<Font>("Arial.ttf"); } catch { } }
            return f;
        }

        private static Vector3 RawHexPos(HexCoord h)
        {
            const float size = 1.04f;
            float x = size * Mathf.Sqrt(3f) * (h.Q + h.R * 0.5f);
            float z = -size * 1.5f * h.R;
            return new Vector3(x, 0f, z);
        }

        private Vector3 HexToWorld(HexCoord h) => RawHexPos(h) - _boardOriginOffset;

        private void StartStageInternal(int stageIndex, bool showTitle)
        {
            StopAllCoroutines();
            _isAiBusy = false;
            _selectedUnitId = -1;
            _hoveredCoord = null;
            _reachableCache.Clear();
            _attackableCache.Clear();

            _engine.LoadStage(stageIndex);
            _boardOriginOffset = RawHexPos(SiegeGameEngine.OffsetToAxial(3, 2));
            RebuildBoardVisuals();
            RebuildUnitVisuals();

            _isGameStarted = !showTitle;
            _titlePanel.SetActive(showTitle);
            _hudTopPanel.SetActive(!showTitle);
            _hudBottomPanel.SetActive(!showTitle);
            _outcomePanel.SetActive(false);

            RefreshHud();
        }

        private void ClearChildren(Transform parent)
        {
            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                Destroy(parent.GetChild(i).gameObject);
            }
        }

        private void RebuildBoardVisuals()
        {
            ClearChildren(_boardRoot);
            _tileObjects.Clear();
            _tileTopRenderers.Clear();
            _citadelFlags.Clear();
            _highlightRings.Clear();

            foreach (var kv in _engine.Tiles)
            {
                HexCoord coord = kv.Key;
                TileState tile = kv.Value;
                Vector3 pos = HexToWorld(coord);
                float elev = tile.Type == TileType.Mountain ? 0.32f : (tile.Type == TileType.Hill ? 0.14f : (tile.Type == TileType.Water ? -0.10f : 0f));

                var tileGo = new GameObject($"Tile_{coord.Q}_{coord.R}");
                tileGo.transform.SetParent(_boardRoot, false);
                tileGo.transform.position = pos + new Vector3(0f, elev, 0f);
                var marker = tileGo.AddComponent<HexTileMarker>();
                marker.Coord = coord;

                var mf = tileGo.AddComponent<MeshFilter>();
                mf.sharedMesh = _hexMesh;
                var mr = tileGo.AddComponent<MeshRenderer>();
                mr.sharedMaterial = HexMeshFactory.CreateLitMaterial(GetTileColor(tile));
                _tileTopRenderers[coord] = mr;

                var col = tileGo.AddComponent<BoxCollider>();
                col.center = new Vector3(0f, -0.12f, 0f);
                col.size = new Vector3(1.55f, 0.35f, 1.55f);

                AddTerrainProp(tileGo.transform, tile);

                // Highlight ring
                var ring = HexMeshFactory.CreateVisualMesh(
                    "Ring",
                    HexMeshFactory.GetUnitCylinderMesh(),
                    HexMeshFactory.CreateUnlitMaterial(Color.cyan)
                );
                ring.transform.SetParent(tileGo.transform, false);
                ring.transform.localPosition = new Vector3(0f, 0.02f, 0f);
                ring.transform.localScale = new Vector3(1.38f, 0.015f, 1.38f);
                ring.SetActive(false);
                _highlightRings[coord] = ring;

                _tileObjects[coord] = tileGo;
            }
        }

        private void AddTerrainProp(Transform parent, TileState tile)
        {
            if (tile.Type == TileType.Forest)
            {
                for (int i = 0; i < 2; i++)
                {
                    var tree = HexMeshFactory.CreateVisualMesh(
                        "Tree",
                        HexMeshFactory.GetUnitCylinderMesh(),
                        HexMeshFactory.CreateLitMaterial(new Color(0.11f, 0.36f, 0.16f))
                    );
                    tree.transform.SetParent(parent, false);
                    tree.transform.localPosition = new Vector3(i == 0 ? -0.25f : 0.25f, 0.20f, i == 0 ? 0.12f : -0.18f);
                    tree.transform.localScale = new Vector3(0.24f, 0.20f, 0.24f);
                }
            }
            else if (tile.Type == TileType.Mountain)
            {
                var peak = HexMeshFactory.CreateVisualMesh(
                    "Peak",
                    HexMeshFactory.GetUnitCubeMesh(),
                    HexMeshFactory.CreateLitMaterial(new Color(0.38f, 0.40f, 0.45f))
                );
                peak.transform.SetParent(parent, false);
                peak.transform.localPosition = new Vector3(0f, 0.25f, 0f);
                peak.transform.localRotation = Quaternion.Euler(20f, 35f, 15f);
                peak.transform.localScale = new Vector3(0.75f, 0.65f, 0.75f);
            }
            else if (tile.Type == TileType.Citadel)
            {
                var tower = HexMeshFactory.CreateVisualMesh(
                    "Tower",
                    HexMeshFactory.GetUnitCubeMesh(),
                    HexMeshFactory.CreateLitMaterial(new Color(0.86f, 0.67f, 0.22f))
                );
                tower.transform.SetParent(parent, false);
                tower.transform.localPosition = new Vector3(0f, 0.22f, 0f);
                tower.transform.localScale = new Vector3(0.55f, 0.44f, 0.55f);

                var flag = HexMeshFactory.CreateVisualMesh(
                    "Flag",
                    HexMeshFactory.GetUnitCubeMesh(),
                    HexMeshFactory.CreateUnlitMaterial(new Color(0.95f, 0.78f, 0.20f))
                );
                flag.transform.SetParent(parent, false);
                flag.transform.localPosition = new Vector3(0f, 0.56f, 0f);
                flag.transform.localScale = new Vector3(0.24f, 0.22f, 0.10f);
                _citadelFlags[tile.Coord] = flag;
            }
        }

        private void RebuildUnitVisuals()
        {
            ClearChildren(_unitsRoot);
            _unitObjects.Clear();
            _unitHpFills.Clear();
            _unitBodyRenderers.Clear();

            for (int i = 0; i < _engine.Units.Count; i++)
            {
                var u = _engine.Units[i];
                if (!u.IsAlive) continue;

                var root = new GameObject($"Unit_{u.Id}_{u.Faction}_{u.Kind}");
                root.transform.SetParent(_unitsRoot, false);
                var marker = root.AddComponent<HexTileMarker>();
                marker.Coord = u.Pos;

                var col = root.AddComponent<BoxCollider>();
                col.center = new Vector3(0f, 0.40f, 0f);
                col.size = new Vector3(0.95f, 0.85f, 0.95f);

                var renderers = new List<Renderer>();
                Color bodyCol = GetUnitColor(u);

                var baseDisc = HexMeshFactory.CreateVisualMesh(
                    "BaseDisc",
                    HexMeshFactory.GetUnitCylinderMesh(),
                    HexMeshFactory.CreateLitMaterial(bodyCol)
                );
                baseDisc.transform.SetParent(root.transform, false);
                baseDisc.transform.localPosition = new Vector3(0f, 0.06f, 0f);
                baseDisc.transform.localScale = new Vector3(0.74f, 0.06f, 0.74f);
                var baseMr = baseDisc.GetComponent<Renderer>();
                renderers.Add(baseMr);

                if (u.Kind == UnitKind.Sword)
                {
                    var torso = HexMeshFactory.CreateVisualMesh(
                        "Torso",
                        HexMeshFactory.GetUnitCubeMesh(),
                        HexMeshFactory.CreateLitMaterial(bodyCol)
                    );
                    torso.transform.SetParent(root.transform, false);
                    torso.transform.localPosition = new Vector3(0f, 0.34f, 0f);
                    torso.transform.localScale = new Vector3(0.42f, 0.48f, 0.42f);
                    renderers.Add(torso.GetComponent<Renderer>());

                    var blade = HexMeshFactory.CreateVisualMesh(
                        "Blade",
                        HexMeshFactory.GetUnitCubeMesh(),
                        HexMeshFactory.CreateLitMaterial(new Color(0.86f, 0.90f, 0.96f))
                    );
                    blade.transform.SetParent(root.transform, false);
                    blade.transform.localPosition = new Vector3(0.24f, 0.45f, 0.08f);
                    blade.transform.localScale = new Vector3(0.08f, 0.54f, 0.14f);
                }
                else if (u.Kind == UnitKind.Archer)
                {
                    var body = HexMeshFactory.CreateVisualMesh(
                        "ArcherBody",
                        HexMeshFactory.GetUnitCylinderMesh(),
                        HexMeshFactory.CreateLitMaterial(bodyCol)
                    );
                    body.transform.SetParent(root.transform, false);
                    body.transform.localPosition = new Vector3(0f, 0.36f, 0f);
                    body.transform.localScale = new Vector3(0.36f, 0.28f, 0.36f);
                    renderers.Add(body.GetComponent<Renderer>());

                    var head = HexMeshFactory.CreateVisualMesh(
                        "ArcherHead",
                        HexMeshFactory.GetUnitSphereMesh(),
                        HexMeshFactory.CreateLitMaterial(bodyCol)
                    );
                    head.transform.SetParent(root.transform, false);
                    head.transform.localPosition = new Vector3(0f, 0.64f, 0f);
                    head.transform.localScale = new Vector3(0.28f, 0.28f, 0.28f);
                    renderers.Add(head.GetComponent<Renderer>());

                    var bow = HexMeshFactory.CreateVisualMesh(
                        "Bow",
                        HexMeshFactory.GetUnitCubeMesh(),
                        HexMeshFactory.CreateLitMaterial(new Color(0.85f, 0.66f, 0.25f))
                    );
                    bow.transform.SetParent(root.transform, false);
                    bow.transform.localPosition = new Vector3(0.22f, 0.42f, 0f);
                    bow.transform.localScale = new Vector3(0.08f, 0.56f, 0.08f);
                }
                else // Cavalry
                {
                    var mount = HexMeshFactory.CreateVisualMesh(
                        "Mount",
                        HexMeshFactory.GetUnitCubeMesh(),
                        HexMeshFactory.CreateLitMaterial(bodyCol)
                    );
                    mount.transform.SetParent(root.transform, false);
                    mount.transform.localPosition = new Vector3(0f, 0.24f, 0f);
                    mount.transform.localScale = new Vector3(0.36f, 0.28f, 0.68f);
                    renderers.Add(mount.GetComponent<Renderer>());

                    var rider = HexMeshFactory.CreateVisualMesh(
                        "Rider",
                        HexMeshFactory.GetUnitSphereMesh(),
                        HexMeshFactory.CreateLitMaterial(bodyCol)
                    );
                    rider.transform.SetParent(root.transform, false);
                    rider.transform.localPosition = new Vector3(0f, 0.50f, -0.04f);
                    rider.transform.localScale = new Vector3(0.32f, 0.34f, 0.32f);
                    renderers.Add(rider.GetComponent<Renderer>());
                }

                // HP bar above unit
                var hpBack = HexMeshFactory.CreateVisualMesh(
                    "HpBack",
                    HexMeshFactory.GetUnitCubeMesh(),
                    HexMeshFactory.CreateUnlitMaterial(new Color(0.08f, 0.08f, 0.10f))
                );
                hpBack.transform.SetParent(root.transform, false);
                hpBack.transform.localPosition = new Vector3(0f, 0.92f, 0f);
                hpBack.transform.localScale = new Vector3(0.76f, 0.09f, 0.09f);

                Color hpCol = u.Faction == Faction.Player ? new Color(0.25f, 0.90f, 0.45f) : new Color(0.95f, 0.32f, 0.30f);
                var hpFill = HexMeshFactory.CreateVisualMesh(
                    "HpFill",
                    HexMeshFactory.GetUnitCubeMesh(),
                    HexMeshFactory.CreateUnlitMaterial(hpCol)
                );
                hpFill.transform.SetParent(root.transform, false);
                hpFill.transform.localPosition = new Vector3(0f, 0.92f, -0.02f);
                hpFill.transform.localScale = new Vector3(0.72f, 0.07f, 0.09f);

                _unitObjects[u.Id] = root;
                _unitHpFills[u.Id] = hpFill.transform;
                _unitBodyRenderers[u.Id] = renderers;
            }

            SyncAllPositionsAndStates();
        }

        private void SyncAllPositionsAndStates()
        {
            foreach (var kv in _engine.Tiles)
            {
                if (_tileTopRenderers.TryGetValue(kv.Key, out var mr))
                {
                    mr.sharedMaterial.color = GetTileColor(kv.Value);
                }
                if (_citadelFlags.TryGetValue(kv.Key, out var flag))
                {
                    flag.GetComponent<Renderer>().sharedMaterial.color = kv.Value.CitadelCaptured
                        ? new Color(0.20f, 0.80f, 1.0f)
                        : new Color(0.95f, 0.78f, 0.20f);
                }
            }

            for (int i = 0; i < _engine.Units.Count; i++)
            {
                var u = _engine.Units[i];
                if (!_unitObjects.TryGetValue(u.Id, out var go)) continue;
                if (!u.IsAlive)
                {
                    go.SetActive(false);
                    continue;
                }
                go.SetActive(true);
                go.GetComponent<HexTileMarker>().Coord = u.Pos;

                float yOffset = 0f;
                if (_engine.Tiles.TryGetValue(u.Pos, out var t))
                {
                    if (t.Type == TileType.Hill) yOffset = 0.14f;
                }
                go.transform.position = HexToWorld(u.Pos) + new Vector3(0f, yOffset, 0f);

                if (_unitHpFills.TryGetValue(u.Id, out var hpTr))
                {
                    float ratio = Mathf.Clamp01((float)u.Hp / Mathf.Max(1, u.MaxHp));
                    hpTr.localScale = new Vector3(0.72f * ratio, 0.07f, 0.09f);
                    hpTr.localPosition = new Vector3(-0.36f * (1f - ratio), 0.92f, -0.02f);
                }

                if (_unitBodyRenderers.TryGetValue(u.Id, out var rends))
                {
                    Color c = GetUnitColor(u);
                    if (u.Faction == Faction.Player && u.HasActed) c *= 0.55f;
                    for (int r = 0; r < rends.Count; r++) rends[r].sharedMaterial.color = c;
                }
            }

            UpdateHighlights();
            RefreshHud();
        }

        private void UpdateHighlights()
        {
            foreach (var kv in _highlightRings)
            {
                kv.Value.SetActive(false);
            }

            var selected = _engine.GetUnitById(_selectedUnitId);
            if (selected == null) return;

            if (_highlightRings.TryGetValue(selected.Pos, out var selRing))
            {
                selRing.SetActive(true);
                selRing.GetComponent<Renderer>().sharedMaterial = HexMeshFactory.CreateUnlitMaterial(new Color(1f, 0.95f, 0.45f));
            }

            for (int i = 0; i < _reachableCache.Count; i++)
            {
                if (_highlightRings.TryGetValue(_reachableCache[i], out var r))
                {
                    r.SetActive(true);
                    r.GetComponent<Renderer>().sharedMaterial = HexMeshFactory.CreateUnlitMaterial(new Color(0.18f, 0.92f, 1.0f));
                }
            }

            for (int i = 0; i < _attackableCache.Count; i++)
            {
                var enemy = _engine.GetUnitById(_attackableCache[i]);
                if (enemy != null && _highlightRings.TryGetValue(enemy.Pos, out var r))
                {
                    r.SetActive(true);
                    r.GetComponent<Renderer>().sharedMaterial = HexMeshFactory.CreateUnlitMaterial(new Color(1.0f, 0.25f, 0.28f));
                }
            }
        }

        private void HandleHexClick(HexCoord coord)
        {
            var clickedUnit = _engine.GetUnitAt(coord);

            if (_selectedUnitId != -1)
            {
                if (clickedUnit != null && clickedUnit.Faction == Faction.Enemy && _attackableCache.Contains(clickedUnit.Id))
                {
                    var res = _engine.TryAttack(_selectedUnitId, clickedUnit.Id);
                    if (res != null)
                    {
                        _sfx.PlayHit();
                        _shakeTimer = 0.16f;
                        if (res.CapturedCitadel) _sfx.PlayCapture();
                        _selectedUnitId = -1;
                        _reachableCache.Clear();
                        _attackableCache.Clear();
                        SyncAllPositionsAndStates();
                        CheckOutcomeAndShowOverlay();
                        return;
                    }
                }

                if (_reachableCache.Contains(coord))
                {
                    if (_engine.TryMoveUnit(_selectedUnitId, coord, out bool captured))
                    {
                        if (captured) _sfx.PlayCapture(); else _sfx.PlayMove();
                        var moved = _engine.GetUnitById(_selectedUnitId);
                        _reachableCache.Clear();
                        _attackableCache = (moved != null && !moved.HasActed) ? _engine.GetAttackableUnitIds(moved.Id) : new List<int>();
                        if (_attackableCache.Count == 0) _selectedUnitId = -1;
                        SyncAllPositionsAndStates();
                        CheckOutcomeAndShowOverlay();
                        return;
                    }
                }
            }

            if (clickedUnit != null && clickedUnit.Faction == Faction.Player && !clickedUnit.HasActed)
            {
                _selectedUnitId = clickedUnit.Id;
                _reachableCache = _engine.GetReachableTiles(clickedUnit.Id);
                _attackableCache = _engine.GetAttackableUnitIds(clickedUnit.Id);
                _sfx.PlaySelect();
                SyncAllPositionsAndStates();
            }
            else
            {
                _selectedUnitId = -1;
                _reachableCache.Clear();
                _attackableCache.Clear();
                SyncAllPositionsAndStates();
            }
        }

        private void CheckOutcomeAndShowOverlay()
        {
            if (_engine.Outcome == GameOutcome.Ongoing) return;
            _isGameStarted = true;
            _outcomePanel.SetActive(true);
            if (_engine.Outcome == GameOutcome.Victory)
            {
                _sfx.PlayVictory();
                int score = _engine.ComputeScore();
                _outcomeTitleText.text = "CITADEL SECURED - VICTORY!";
                _outcomeTitleText.color = new Color(1.0f, 0.86f, 0.30f);
                _outcomeDetailText.text = $"Stage {_engine.StageIndex + 1}: {_engine.StageName}\nTurn {_engine.CurrentTurn}/{_engine.MaxTurns}  |  Score: {score}";
                _nextStageButton.gameObject.SetActive(_engine.StageIndex + 1 < SiegeGameEngine.StageCount);
            }
            else
            {
                _sfx.PlayDefeat();
                _outcomeTitleText.text = "SIEGE FAILED - DEFEAT";
                _outcomeTitleText.color = new Color(1.0f, 0.42f, 0.42f);
                _outcomeDetailText.text = $"Stage {_engine.StageIndex + 1}: {_engine.StageName}\n{_engine.LastEventMessage}";
                _nextStageButton.gameObject.SetActive(false);
            }
        }

        private void UpdateCameraShake()
        {
            if (_cam == null) return;
            if (_shakeTimer > 0f)
            {
                _shakeTimer -= Time.deltaTime;
                Vector3 jitter = UnityEngine.Random.insideUnitSphere * 0.14f;
                jitter.z = 0f;
                _cam.transform.position = _baseCamPos + jitter;
                if (_shakeTimer <= 0f) _cam.transform.position = _baseCamPos;
            }
        }

        private static Color GetTileColor(TileState t)
        {
            switch (t.Type)
            {
                case TileType.Forest: return new Color(0.18f, 0.45f, 0.25f);
                case TileType.Hill: return new Color(0.62f, 0.52f, 0.34f);
                case TileType.Water: return new Color(0.11f, 0.31f, 0.48f);
                case TileType.Mountain: return new Color(0.35f, 0.37f, 0.42f);
                case TileType.Citadel: return t.CitadelCaptured ? new Color(0.22f, 0.65f, 0.88f) : new Color(0.84f, 0.64f, 0.20f);
                default: return new Color(0.52f, 0.66f, 0.34f);
            }
        }

        private static Color GetUnitColor(UnitState u)
        {
            return u.Faction == Faction.Player ? new Color(0.16f, 0.48f, 0.94f) : new Color(0.86f, 0.22f, 0.24f);
        }

        private void RefreshHud()
        {
            if (_stageText == null) return;
            var (cap, tot) = _engine.GetCitadelProgress();
            int pAlive = _engine.CountAlive(Faction.Player);
            int eAlive = _engine.CountAlive(Faction.Enemy);

            _stageText.text = $"STAGE {_engine.StageIndex + 1}/{SiegeGameEngine.StageCount}: {_engine.StageName.ToUpperInvariant()}";
            _turnText.text = $"TURN {_engine.CurrentTurn}/{_engine.MaxTurns}";
            _citadelText.text = $"CITADELS {cap}/{tot}";
            _unitsText.text = $"BLUE {pAlive}  vs  RED {eAlive}";
            _statusBannerText.text = _engine.LastEventMessage;
            if (_undoButton != null) _undoButton.interactable = _engine.CanUndoMove;

            var sel = _engine.GetUnitById(_selectedUnitId);
            if (sel != null)
            {
                _selectionText.text = $"SELECTED: {sel.Kind}  |  HP {sel.Hp}/{sel.MaxHp}  ATK {sel.Atk}  MOV {sel.Mov}  RNG {sel.Rng}";
            }
            else
            {
                _selectionText.text = "Click a BLUE unit (or press Tab) -> move to CYAN hex or attack RED enemy";
            }
            ApplyHoverReadout();
        }

        private void CycleReadyPlayerUnit()
        {
            var ready = new List<UnitState>();
            for (int i = 0; i < _engine.Units.Count; i++)
            {
                var u = _engine.Units[i];
                if (u.IsAlive && u.Faction == Faction.Player && !u.HasActed) ready.Add(u);
            }
            if (ready.Count == 0) return;

            int nextIdx = 0;
            for (int i = 0; i < ready.Count; i++)
            {
                if (ready[i].Id == _selectedUnitId)
                {
                    nextIdx = (i + 1) % ready.Count;
                    break;
                }
            }
            var nextUnit = ready[nextIdx];
            _selectedUnitId = nextUnit.Id;
            _reachableCache = _engine.GetReachableTiles(nextUnit.Id);
            _attackableCache = _engine.GetAttackableUnitIds(nextUnit.Id);
            _sfx.PlaySelect();
            SyncAllPositionsAndStates();
        }

        private void UpdateHoverRaycast()
        {
            if (_cam == null || (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()))
            {
                if (_hoveredCoord.HasValue)
                {
                    _hoveredCoord = null;
                    RefreshHud();
                }
                return;
            }
            Ray ray = _cam.ScreenPointToRay(Input.mousePosition);
            if (Physics.Raycast(ray, out RaycastHit hit, 120f))
            {
                var marker = hit.collider.GetComponentInParent<HexTileMarker>();
                if (marker != null)
                {
                    if (!_hoveredCoord.HasValue || _hoveredCoord.Value != marker.Coord)
                    {
                        _hoveredCoord = marker.Coord;
                        RefreshHud();
                    }
                    return;
                }
            }
            if (_hoveredCoord.HasValue)
            {
                _hoveredCoord = null;
                RefreshHud();
            }
        }

        private void ApplyHoverReadout()
        {
            if (!_hoveredCoord.HasValue || _selectionText == null) return;
            var hc = _hoveredCoord.Value;
            var sel = _engine.GetUnitById(_selectedUnitId);
            var hoveredUnit = _engine.GetUnitAt(hc);
            if (sel != null && hoveredUnit != null && hoveredUnit.Faction == Faction.Enemy && _attackableCache.Contains(hoveredUnit.Id))
            {
                var prev = _engine.PreviewCombat(sel.Id, hoveredUnit.Id);
                if (prev != null)
                {
                    int defBonus = _engine.Tiles.TryGetValue(hoveredUnit.Pos, out var dt) ? dt.DefenseBonus : 0;
                    string koTag = prev.DefenderDefeated ? " [KO!]" : "";
                    _selectionText.text = $"FORECAST: {sel.Kind} -> {hoveredUnit.Kind} | DMG {prev.DamageToDefender} (DEF +{defBonus}) | CTR {prev.CounterDamage}{koTag}";
                    return;
                }
            }
            if (sel == null && _engine.Tiles.TryGetValue(hc, out var hTile))
            {
                string passStr = hTile.IsPassable ? (hTile.DefenseBonus > 0 ? $"DEF +{hTile.DefenseBonus}" : "Passable") : "Impassable";
                _selectionText.text = $"TERRAIN: {hTile.Type} ({passStr}) | Click a BLUE unit or press Tab";
            }
        }

        // ---------------------------------------------------------------------
        // Button handlers
        // ---------------------------------------------------------------------
        private void OnPlayStageClicked(int stageIdx)
        {
            _sfx.PlaySelect();
            StartStageInternal(stageIdx, showTitle: false);
        }

        private void OnEndTurnClicked()
        {
            if (!_isGameStarted || _isAiBusy || _engine.Outcome != GameOutcome.Ongoing) return;
            StartCoroutine(RunAiTurnCoroutine());
        }

        private IEnumerator RunAiTurnCoroutine()
        {
            _isAiBusy = true;
            _selectedUnitId = -1;
            _reachableCache.Clear();
            _attackableCache.Clear();
            _statusBannerText.text = "Enemy turn...";
            yield return new WaitForSeconds(0.18f);

            var combats = _engine.EndPlayerTurn();
            if (combats.Count > 0)
            {
                _sfx.PlayHit();
                _shakeTimer = 0.14f;
            }
            SyncAllPositionsAndStates();
            _isAiBusy = false;
            CheckOutcomeAndShowOverlay();
        }

        private void OnRetryClicked()
        {
            _sfx.PlaySelect();
            StartStageInternal(_engine.StageIndex, showTitle: false);
        }

        private void OnUndoMoveClicked()
        {
            if (!_isGameStarted || _isAiBusy || !_engine.CanUndoMove) return;
            if (_engine.UndoLastMove())
            {
                _selectedUnitId = -1;
                _reachableCache.Clear();
                _attackableCache.Clear();
                _sfx.PlaySelect();
                SyncAllPositionsAndStates();
            }
        }

        private void OnTitleClicked()
        {
            _sfx.PlaySelect();
            StartStageInternal(_engine.StageIndex, showTitle: true);
        }

        private void OnNextStageClicked()
        {
            _sfx.PlaySelect();
            StartStageInternal((_engine.StageIndex + 1) % SiegeGameEngine.StageCount, showTitle: false);
        }

        private void OnToggleSfxClicked()
        {
            _sfx.Muted = !_sfx.Muted;
            _sfxButtonText.text = _sfx.Muted ? "SFX: OFF" : "SFX: ON";
            if (!_sfx.Muted) _sfx.PlaySelect();
        }

        private void OnOpenFullGameClicked()
        {
            Application.OpenURL(SiegeGameEngine.FullGameUrl);
        }

        // ---------------------------------------------------------------------
        // Procedural uGUI Builder
        // ---------------------------------------------------------------------
        private void BuildUi()
        {
            var canvasGo = new GameObject("Canvas");
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(960f, 600f);
            scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<GraphicRaycaster>();

            // Top HUD bar
            _hudTopPanel = CreatePanel(canvasGo.transform, "HudTop", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -48f), new Vector2(0f, 0f), new Color(0.05f, 0.08f, 0.14f, 0.90f));
            _stageText = CreateText(_hudTopPanel.transform, "StageText", "STAGE 1", 15, FontStyle.Bold, TextAnchor.MiddleLeft, new Vector2(16f, 0f), new Vector2(280f, 48f), new Color(0.95f, 0.85f, 0.45f));
            _turnText = CreateText(_hudTopPanel.transform, "TurnText", "TURN 1/8", 15, FontStyle.Bold, TextAnchor.MiddleCenter, new Vector2(310f, 0f), new Vector2(140f, 48f), Color.white);
            _citadelText = CreateText(_hudTopPanel.transform, "CitadelText", "CITADELS 0/1", 15, FontStyle.Bold, TextAnchor.MiddleCenter, new Vector2(465f, 0f), new Vector2(160f, 48f), new Color(0.35f, 0.88f, 1f));
            _unitsText = CreateText(_hudTopPanel.transform, "UnitsText", "BLUE 3 vs RED 3", 14, FontStyle.Normal, TextAnchor.MiddleRight, new Vector2(635f, 0f), new Vector2(180f, 48f), new Color(0.86f, 0.90f, 0.96f));
            var sfxBtn = CreateButton(_hudTopPanel.transform, "SfxBtn", "SFX: ON", new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-62f, 0f), new Vector2(104f, 32f), new Color(0.18f, 0.26f, 0.40f), OnToggleSfxClicked);
            _sfxButtonText = sfxBtn.GetComponentInChildren<Text>();

            // Bottom HUD bar
            _hudBottomPanel = CreatePanel(canvasGo.transform, "HudBottom", new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 0f), new Vector2(0f, 68f), new Color(0.05f, 0.08f, 0.14f, 0.92f));
            _statusBannerText = CreateText(_hudBottomPanel.transform, "Banner", "Ready", 14, FontStyle.Bold, TextAnchor.MiddleLeft, new Vector2(16f, 36f), new Vector2(470f, 28f), new Color(0.95f, 0.90f, 0.65f));
            _selectionText = CreateText(_hudBottomPanel.transform, "Selection", "Select a unit", 13, FontStyle.Normal, TextAnchor.MiddleLeft, new Vector2(16f, 8f), new Vector2(470f, 26f), new Color(0.82f, 0.88f, 0.96f));
            _undoButton = CreateButton(_hudBottomPanel.transform, "UndoBtn", "UNDO (Z)", new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-356f, 0f), new Vector2(88f, 40f), new Color(0.28f, 0.36f, 0.52f), OnUndoMoveClicked);
            _undoButton.interactable = false;
            CreateButton(_hudBottomPanel.transform, "EndTurnBtn", "END TURN", new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-240f, 0f), new Vector2(118f, 40f), new Color(0.16f, 0.52f, 0.86f), OnEndTurnClicked);
            CreateButton(_hudBottomPanel.transform, "RetryBtn", "RETRY", new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-128f, 0f), new Vector2(88f, 40f), new Color(0.24f, 0.30f, 0.42f), OnRetryClicked);
            CreateButton(_hudBottomPanel.transform, "TitleBtn", "TITLE", new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-44f, 0f), new Vector2(68f, 40f), new Color(0.18f, 0.22f, 0.32f), OnTitleClicked);

            // Title overlay
            _titlePanel = CreatePanel(canvasGo.transform, "TitlePanel", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, new Color(0.03f, 0.05f, 0.10f, 0.78f));
            var card = CreatePanel(_titlePanel.transform, "TitleCard", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-300f, -155f), new Vector2(300f, 155f), new Color(0.08f, 0.12f, 0.22f, 0.96f));
            CreateCenteredText(card.transform, "TitleH1", "HEXCIV MINI", 36, FontStyle.Bold, new Vector2(0f, 102f), new Vector2(540f, 48f), new Color(0.96f, 0.82f, 0.32f));
            CreateCenteredText(card.transform, "TitleSub", "10-TURN SIEGE v0.3  |  5-STAGE TACTICAL HEX WEBGL", 14, FontStyle.Bold, new Vector2(0f, 62f), new Vector2(540f, 26f), new Color(0.80f, 0.88f, 0.98f));
            CreateCenteredText(card.transform, "TitleRule", "Capture all Golden Citadels before turns expire.\nForest & Hills grant +1 DEF. Archers strike from range 2. Press Z to Undo.", 13, FontStyle.Normal, new Vector2(0f, 16f), new Vector2(540f, 48f), new Color(0.75f, 0.82f, 0.90f));
            CreateButton(card.transform, "PlayS1", "STAGE 1", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-224f, -52f), new Vector2(104f, 44f), new Color(0.16f, 0.54f, 0.88f), () => OnPlayStageClicked(0));
            CreateButton(card.transform, "PlayS2", "STAGE 2", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-112f, -52f), new Vector2(104f, 44f), new Color(0.20f, 0.38f, 0.62f), () => OnPlayStageClicked(1));
            CreateButton(card.transform, "PlayS3", "STAGE 3", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -52f), new Vector2(104f, 44f), new Color(0.20f, 0.38f, 0.62f), () => OnPlayStageClicked(2));
            CreateButton(card.transform, "PlayS4", "STAGE 4", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(112f, -52f), new Vector2(104f, 44f), new Color(0.18f, 0.56f, 0.44f), () => OnPlayStageClicked(3));
            CreateButton(card.transform, "PlayS5", "STAGE 5", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(224f, -52f), new Vector2(104f, 44f), new Color(0.68f, 0.42f, 0.14f), () => OnPlayStageClicked(4));
            CreateButton(card.transform, "FullGameTitle", "Full Version: HexCiv (Win 64-bit / 50-Turn Uruk Campaign)", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -112f), new Vector2(440f, 34f), new Color(0.45f, 0.34f, 0.12f), OnOpenFullGameClicked);

            // Outcome overlay
            _outcomePanel = CreatePanel(canvasGo.transform, "OutcomePanel", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, new Color(0.03f, 0.05f, 0.10f, 0.76f));
            var outCard = CreatePanel(_outcomePanel.transform, "OutcomeCard", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-240f, -135f), new Vector2(240f, 135f), new Color(0.08f, 0.12f, 0.22f, 0.97f));
            _outcomeTitleText = CreateCenteredText(outCard.transform, "OutTitle", "VICTORY!", 26, FontStyle.Bold, new Vector2(0f, 82f), new Vector2(440f, 42f), new Color(1f, 0.85f, 0.30f));
            _outcomeDetailText = CreateCenteredText(outCard.transform, "OutDetail", "Score: 0", 16, FontStyle.Normal, new Vector2(0f, 22f), new Vector2(440f, 56f), Color.white);
            _nextStageButton = CreateButton(outCard.transform, "NextStageBtn", "NEXT STAGE", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-95f, -44f), new Vector2(160f, 42f), new Color(0.18f, 0.60f, 0.36f), OnNextStageClicked);
            CreateButton(outCard.transform, "PlayAgainBtn", "PLAY AGAIN", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(95f, -44f), new Vector2(160f, 42f), new Color(0.22f, 0.44f, 0.78f), OnRetryClicked);
            CreateButton(outCard.transform, "FullGameOut", "Full Game: HexCiv (Win 64-bit)", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -98f), new Vector2(360f, 34f), new Color(0.45f, 0.34f, 0.12f), OnOpenFullGameClicked);
            _outcomePanel.SetActive(false);
        }

        private GameObject CreatePanel(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = offsetMin;
            rt.offsetMax = offsetMax;
            go.GetComponent<Image>().color = color;
            return go;
        }

        private Text CreateText(Transform parent, string name, string content, int fontSize, FontStyle style, TextAnchor align, Vector2 anchoredPos, Vector2 size, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 0f);
            rt.anchorMax = new Vector2(0f, 0f);
            rt.pivot = new Vector2(0f, 0f);
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = size;
            var txt = go.GetComponent<Text>();
            txt.font = _uiFont;
            txt.text = content;
            txt.fontSize = fontSize;
            txt.fontStyle = style;
            txt.alignment = align;
            txt.color = color;
            txt.raycastTarget = false;
            return txt;
        }

        private Text CreateCenteredText(Transform parent, string name, string content, int fontSize, FontStyle style, Vector2 pos, Vector2 size, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            var txt = go.GetComponent<Text>();
            txt.font = _uiFont;
            txt.text = content;
            txt.fontSize = fontSize;
            txt.fontStyle = style;
            txt.alignment = TextAnchor.MiddleCenter;
            txt.color = color;
            txt.raycastTarget = false;
            return txt;
        }

        private Button CreateButton(Transform parent, string name, string label, Vector2 anchorMin, Vector2 anchorMax, Vector2 pos, Vector2 size, Color bgColor, UnityEngine.Events.UnityAction onClick)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            go.GetComponent<Image>().color = bgColor;
            var btn = go.GetComponent<Button>();
            btn.onClick.AddListener(onClick);

            var txtGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
            txtGo.transform.SetParent(go.transform, false);
            var trt = txtGo.GetComponent<RectTransform>();
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = Vector2.zero;
            trt.offsetMax = Vector2.zero;
            var txt = txtGo.GetComponent<Text>();
            txt.font = _uiFont;
            txt.text = label;
            txt.fontSize = 14;
            txt.fontStyle = FontStyle.Bold;
            txt.alignment = TextAnchor.MiddleCenter;
            txt.color = Color.white;
            txt.raycastTarget = false;
            return btn;
        }
    }
}
