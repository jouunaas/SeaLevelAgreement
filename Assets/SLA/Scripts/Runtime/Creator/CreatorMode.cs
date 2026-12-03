using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using SLA.Game;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace SLA.Creator
{
    /// <summary>
    /// The Character Creator inside the game's player (`Character Creator.cmd` -> Tools/creator.ps1 -> the player with
    /// `-slaCreator body/founder_body`). Ported 2026-12-03 from MokkiWeekend's Cast Workshop + Character Creator (a mode of
    /// the sauna player, SaunaDemo.Workshop*.cs / SaunaDemo.Creator*.cs): the same profile folders, step scripts
    /// (CharacterWork/Creator/creator.sh), model files (.castmesh), layer files (tune/weights.json) and controls, with this
    /// game's poses (FounderActor drives the model exactly as in play) and "Post to game" (rig, graft into the game's
    /// founder, build the player). Plan and state: Docs/CREATOR_PORT.md.
    ///
    /// Views: "Blender view" (right mouse orbits, middle mouse pans, wheel zooms, F turns round the point under the mouse)
    /// and "First person" (the founder as another player sees him: the game's eye height and field of view; right mouse
    /// looks, WASD walks). Keys: H hides the panel, B shows the bones, Ctrl+Z / Ctrl+Y / Ctrl+S in the open tab.
    /// Nothing here touches PlayerPrefs, the network or Steam.
    /// </summary>
    public sealed partial class CreatorMode : MonoBehaviour
    {
        const int OverlayLayer = 31;
        const float PanelW = 410f;

        // ---- where
        string _root, _kind = "body", _name = "founder_body", _dir, _bash;
        // ---- studio
        Camera _cam, _overCam;
        // ---- the model
        GameObject _model; FounderActor _actor; string _modelFile = "", _libBuilt = "", _libWeightsLayer = "";
        readonly List<(Transform t, Vector3 p, Quaternion r)> _restT = new List<(Transform, Vector3, Quaternion)>();
        readonly HashSet<string> _deform = new HashSet<string>();
        readonly Dictionary<string, Vector3> _boneRest = new Dictionary<string, Vector3>();   // (Unity model space)
        sealed class Part { public SkinnedMeshRenderer smr; public Mesh mesh, baked; public int[] tris; public Vector3[] rest; public MeshCollider col; }
        readonly List<Part> _parts = new List<Part>();
        bool _collDirty = true;
        // ---- what the mouse is on
        bool _hover; Vector3 _hitRest, _hitWorld, _hitNormal; Part _hitPart;
        // ---- view
        int _view;                                             // 0 Blender view (orbit), 1 first person
        Vector3 _pivot = new Vector3(0, 1f, 0); float _yaw = 180f, _pitch = 6f, _dist = 3.4f;
        Vector3 _fpPos = new Vector3(0, Player.Eye, 2.4f); float _fpYaw = 180f, _fpPitch = 8f;
        bool _hideUi, _bonesOn;
        // ---- tabs
        int _tab = 1; static readonly string[] Tabs = { "Body", "Weights", "Preview", "Face", "Animate", "Materials", "Paint", "Shape" };
        string _status = "", _warn = "";
        Vector2 _scroll;
        // ---- the game's poses (FounderActor's inputs)
        int _pose = 1; float _phase = 0.9f, _aim, _turn; bool _moving, _poseDirty = true;
        static readonly string[] Poses = { "T-pose", "Idle", "Walk", "Run", "Carry", "Point", "Badge", "Swim", "Climb", "Winch", "Crane" };

        // ================================================================ start

        void Start()
        {
            Application.runInBackground = true;
            string open = Args.Get("-slaCreator", "body/founder_body");
            int slash = open.IndexOf('/');
            if (slash > 0) { _kind = open.Substring(0, slash); _name = open.Substring(slash + 1); }
            _root = FindRoot();
            _bash = FindBash();
            if (_root == null) _warn = "The project folder was not found (start the Creator with Character Creator.cmd): nothing can be saved or run.";
            else _dir = Path.Combine(_root, "CharacterWork", "Profiles", _kind == "head" ? "heads" : _kind == "character" ? "characters" : "bodies", _name);
            BuildStudio();
            LoadModel();
            if (_kind != "body") _warn = "Only bodies are ported so far (Docs/CREATOR_PORT.md): heads and characters come with the face slice.";
            string check = Args.Get("-slaCreatorCheck");
            if (!string.IsNullOrEmpty(check)) StartCoroutine(CheckRun(check));
        }

        static string FindRoot()
        {
            string a = Args.Get("-slaRoot");
            if (!string.IsNullOrEmpty(a) && File.Exists(Path.Combine(a, "CharacterWork", "Creator", "creator.sh"))) return Path.GetFullPath(a);
            var d = new DirectoryInfo(Application.dataPath);
            for (int i = 0; i < 6 && d != null; i++, d = d.Parent)
                if (File.Exists(Path.Combine(d.FullName, "CharacterWork", "Creator", "creator.sh"))) return d.FullName;
            return null;
        }

        static string FindBash()
        {
            foreach (var p in new[] { @"C:\Program Files\Git\bin\bash.exe", @"C:\Program Files (x86)\Git\bin\bash.exe",
                                      Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\Git\bin\bash.exe") })
                if (File.Exists(p)) return p;
            return null;
        }

        void BuildStudio()
        {
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.52f, 0.55f, 0.60f);
            RenderSettings.ambientEquatorColor = new Color(0.36f, 0.37f, 0.40f);
            RenderSettings.ambientGroundColor = new Color(0.18f, 0.18f, 0.19f);
            RenderSettings.fog = false;
            var camGo = new GameObject("Creator camera"); _cam = camGo.AddComponent<Camera>(); camGo.tag = "MainCamera";
            _cam.clearFlags = CameraClearFlags.SolidColor; _cam.backgroundColor = new Color(0.235f, 0.235f, 0.235f);
            _cam.nearClipPlane = 0.02f; _cam.farClipPlane = 200f; _cam.fieldOfView = 30f;
            _cam.cullingMask = ~(1 << OverlayLayer);
            camGo.AddComponent<AudioListener>();
            // the overlay (bones, points, the brush ring) on top of the model: a second camera in the URP stack
            var ov = new GameObject("Creator overlay camera"); ov.transform.SetParent(camGo.transform, false);
            _overCam = ov.AddComponent<Camera>(); _overCam.cullingMask = 1 << OverlayLayer; _overCam.clearFlags = CameraClearFlags.Depth;
            var ovData = _overCam.GetUniversalAdditionalCameraData(); ovData.renderType = CameraRenderType.Overlay;
            _cam.GetUniversalAdditionalCameraData().cameraStack.Add(_overCam);
            // three lights, as the donor's studio (FaceStudy StudioRig): key with shadows, fill, rim
            Light L(string n, Vector3 euler, float i, Color c, bool shadows)
            {
                var l = new GameObject(n).AddComponent<Light>(); l.type = LightType.Directional; l.transform.rotation = Quaternion.Euler(euler);
                l.intensity = i; l.color = c; l.shadows = shadows ? LightShadows.Soft : LightShadows.None; return l;
            }
            L("Key", new Vector3(38, 150, 0), 1.25f, new Color(1f, 0.97f, 0.92f), true);
            L("Fill", new Vector3(18, 235, 0), 0.45f, new Color(0.85f, 0.9f, 1f), false);
            L("Rim", new Vector3(28, 20, 0), 0.7f, Color.white, false);
            // a floor with a grid (the Blender view's)
            var floor = GameObject.CreatePrimitive(PrimitiveType.Plane); floor.name = "Floor"; Destroy(floor.GetComponent<Collider>());
            floor.transform.localScale = new Vector3(4, 1, 4);
            var grid = new Texture2D(64, 64, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 8 };
            var px = new Color32[64 * 64];
            for (int y = 0; y < 64; y++) for (int x = 0; x < 64; x++) px[y * 64 + x] = x == 0 || y == 0 ? new Color32(96, 96, 96, 255) : new Color32(58, 58, 58, 255);
            grid.SetPixels32(px); grid.Apply(true);
            var fm = new Material(Shader.Find("Universal Render Pipeline/Unlit")); fm.SetTexture("_BaseMap", grid); fm.SetTextureScale("_BaseMap", new Vector2(40, 40));
            floor.GetComponent<Renderer>().sharedMaterial = fm;
            floor.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            BuildOverlay();
        }

        // ================================================================ the model

        string ModelFile()
        {
            if (_dir == null) return null;
            foreach (var f in new[] { "body.castmesh", "body_src.castmesh" }) { var p = Path.Combine(_dir, "build", f); if (File.Exists(p)) return p; }
            return null;
        }

        /// <summary>(Re)load the profile's model: the rigged body if there is one, else the imported mesh.</summary>
        void LoadModel()
        {
            WtRelease();
            ClearBoneLines();
            if (_model) Destroy(_model);
            _model = null; _actor = null; _parts.Clear(); _restT.Clear(); _deform.Clear(); _boneRest.Clear();
            string f = ModelFile(); _modelFile = f ?? "";
            if (f == null) { _status = "No model yet: run the Import step (Body tab)."; return; }
            try
            {
                var data = CastModelFile.Read(f);
                _model = CastModelFile.Build(data, null);
                _model.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                ReadLibrary(Path.ChangeExtension(f, null) + "_library.json");
                foreach (var t in _model.GetComponentsInChildren<Transform>(true)) { _restT.Add((t, t.localPosition, t.localRotation)); }
                foreach (var t in _model.GetComponentsInChildren<Transform>(true)) _boneRest[t.name] = t.position;
                _model.SetActive(true);
                foreach (var smr in _model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    var m = smr.sharedMesh; var v = m.vertices; var rest = new Vector3[v.Length];
                    for (int i = 0; i < v.Length; i++) rest[i] = CastModelFile.ToBlender(v[i]);
                    var p = new Part { smr = smr, mesh = m, tris = m.triangles, rest = rest, baked = new Mesh { name = m.name + " (baked)" } };
                    p.col = smr.gameObject.AddComponent<MeshCollider>();
                    _parts.Add(p);
                }
                // the game's poses: FounderActor on this model (its face and gear joints stood in for while a body has none)
                bool hasTrunk = _model.transform.Find("Root") != null || FindDeep(_model.transform, "Hips") != null;
                if (hasTrunk && FindDeep(_model.transform, "UpperArm.L") != null)
                {
                    _actor = FounderActor.Attach(_model, 1, true);
                    if (!_actor.Ok) { Destroy(_actor); _actor = null; _warn = "This model lacks joints the game needs (the log names them): poses are off."; }
                }
                _collDirty = true; _poseDirty = true;
                FrameBody();
                _status = string.Format(CultureInfo.InvariantCulture, "Opened {0}: {1} parts, {2} joints{3}.", Path.GetFileName(f), _parts.Count, data.boneName.Length,
                    _actor != null && _actor.StandIns.Length > 0 ? " (the game's face and gear joints stood in for: " + _actor.StandIns.Length + ")" : "");
                PtLoad();
                WtBuild();
                if (_tab >= FaceTab) _model.SetActive(false);   // (the Face tab and the ones after it show the founder's face model instead)
            }
            catch (Exception e) { Debug.LogException(e); _status = "Could not open " + f + ": " + e.Message; }
        }

        static Transform FindDeep(Transform t, string n)
        {
            if (t.name == n) return t;
            for (int i = 0; i < t.childCount; i++) { var r = FindDeep(t.GetChild(i), n); if (r) return r; }
            return null;
        }

        void ReadLibrary(string path)
        {
            _libBuilt = ""; _libWeightsLayer = "";
            if (!File.Exists(path)) return;
            var j = Json.Parse(File.ReadAllText(path));
            _libBuilt = j.S("built"); _libWeightsLayer = j.S("weightsLayer");
            if (j.Has("deform")) foreach (var o in j.Arr("deform")) _deform.Add(o as string);
        }

        /// <summary>The pose the model shows: the bind pose (T), or the game's own pose from FounderActor's inputs.</summary>
        void ApplyPose()
        {
            if (_model == null) return;
            bool bind = _pose == 0 || _actor == null || PtScreenOn;
            if (bind)
            {
                if (!_poseDirty) return;
                foreach (var (t, p, r) in _restT) if (t) { t.localPosition = p; t.localRotation = r; }
                _poseDirty = false; _collDirty = true; return;
            }
            bool loco = _pose == 2 || _pose == 3 || _pose == 7 || _pose == 8;
            if (!_poseDirty && !(_moving && (loco || _pose == 1 || _pose >= 9))) return;
            var a = _actor;
            a.Velocity = _model.transform.forward * (_pose == 2 ? 1.6f : _pose == 3 ? Player.RunSpeed : 0f);
            a.Holding = _pose == 4; a.Pointing = _pose == 5; a.Presenting = _pose == 6; a.Swim = _pose == 7; a.Climb = _pose == 8; a.Winch = _pose == 9; a.Crane = _pose == 10;
            a.AimPitch = _aim;
            a.PhaseHold = _moving ? -1f : _phase;
            if (Mathf.Abs(_turn) > 0.5f)
            {
                var eye = a.EyePoint; var dir = Quaternion.Euler(0, _turn, 0) * _model.transform.forward;
                a.Attend(eye + dir * 2f, "creator", 1);
            }
            if (_poseDirty) { foreach (var (t, p, r) in _restT) if (t) { t.localPosition = p; t.localRotation = r; } a.Tick(0.02f, true); a.Tick(0.02f, true); }
            else a.Tick(Time.deltaTime, false);
            _poseDirty = false; _collDirty = true;
        }

        void BakeColliders()
        {
            foreach (var p in _parts)
            {
                if (!p.smr) continue;
                p.smr.BakeMesh(p.baked, true);
                p.col.sharedMesh = null; p.col.sharedMesh = p.baked;
            }
            Physics.SyncTransforms();
            _collDirty = false;
        }

        /// <summary>The model under a screen ray: the hit in the world and at rest (Blender armature space, the layer files' space).</summary>
        bool Ray(Ray r, out Vector3 rest, out Vector3 world, out Vector3 normal, out Part part)
        {
            rest = world = normal = Vector3.zero; part = null;
            if (!Physics.Raycast(r, out var h, 100f, ~(1 << OverlayLayer))) return false;
            foreach (var p in _parts) if (p.col == h.collider) part = p;
            if (part == null || h.triangleIndex < 0 || h.triangleIndex * 3 + 2 >= part.tris.Length) return false;
            var b = h.barycentricCoordinate; int t = h.triangleIndex * 3;
            rest = part.rest[part.tris[t]] * b.x + part.rest[part.tris[t + 1]] * b.y + part.rest[part.tris[t + 2]] * b.z;
            world = h.point; normal = h.normal; return true;
        }

        // ================================================================ per frame

        void Update()
        {
            RunPoll();
            bool typing = GUIUtility.keyboardControl != 0;
            bool ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl), shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            bool alt = Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);
            Vector3 mp = Input.mousePosition;
            bool overUi = OverUi(mp);
            if (!typing)
            {
                if (ctrl)
                {
                    if (Input.GetKeyDown(KeyCode.Z)) { if (_tab == 1) WtUndoRedo(true); else if (_tab == PaintTab) PaintUndoRedo(true); else if (_tab == ShapeTab) ShapeUndoRedo(true); }
                    if (Input.GetKeyDown(KeyCode.Y)) { if (_tab == 1) WtUndoRedo(false); else if (_tab == PaintTab) PaintUndoRedo(false); else if (_tab == ShapeTab) ShapeUndoRedo(false); }
                    if (Input.GetKeyDown(KeyCode.S)) { if (_tab == 1) WtSave(); else if (_tab == 0 && PtScreenOn) PtSave(); else if (_tab == FaceTab) { if (_faceBuild) { if (_faceMkDirty && !Busy) Queue(FaceSaveMarkersJob()); } else FaceSaveTable(); } else if (_tab == AnimTab) AnimSave(); else if (_tab == MatTab) MatSave(); else if (_tab == PaintTab) PaintSave(); else if (_tab == ShapeTab) ShapeSave(); }
                }
                else
                {
                    if (Input.GetKeyDown(KeyCode.H)) _hideUi = !_hideUi;
                    if (Input.GetKeyDown(KeyCode.B)) _bonesOn = !_bonesOn;
                    if (Input.GetKeyDown(KeyCode.F) && _view == 0) FocusUnder(mp);
                    if (Input.GetKeyDown(KeyCode.Tab)) SetView(1 - _view);
                }
            }
            ApplyPose();
            bool brushing = Input.GetMouseButton(0) && !overUi;
            if (_collDirty && !(_moving && _pose != 0 && !PtScreenOn) && !(brushing && _parts.Count > 0 && WtStroking)) BakeColliders();
            _hover = !overUi && _view == 0 && Ray(_cam.ScreenPointToRay(mp), out _hitRest, out _hitWorld, out _hitNormal, out _hitPart);
            if (_tab == 1) WtUpdate(overUi, alt, typing, ctrl); else WtShow(false);   // (the heat map belongs to the Weights tab)
            if (_tab == 0 && PtScreenOn) PtUpdate(overUi);
            if (_tab == FaceTab) FaceUpdate(); else if (_tab == AnimTab) AnimUpdate(); else if (_tab >= MatTab) LookUpdate(overUi, ctrl, alt);
            if (_view == 0) OrbitUpdate(overUi, alt); else FirstPersonUpdate(overUi);
            OverlayUpdate();
        }

        bool OverUi(Vector3 mp)
        {
            float s = Screen.height / 1080f;
            if (!_hideUi && mp.x < PanelW * s) return true;
            float y = Screen.height - mp.y;   // (GUI coordinates)
            return y < 44 * s && mp.x > Screen.width - 560 * s;   // the view bar
        }

        void SetView(int v)
        {
            _view = v;
            if (v == 1) { _cam.fieldOfView = 74f; _cam.nearClipPlane = 0.05f; } else { _cam.fieldOfView = 30f; _cam.nearClipPlane = 0.02f; }
        }

        void OrbitUpdate(bool overUi, bool alt)
        {
            float dx = Input.GetAxisRaw("Mouse X"), dy = Input.GetAxisRaw("Mouse Y");
            if (Input.GetMouseButton(1) || (alt && Input.GetMouseButton(0) && _tab != 1)) { _yaw += dx * 4f; _pitch = Mathf.Clamp(_pitch - dy * 4f, -85f, 85f); }
            if (Input.GetMouseButton(2))
            {
                var t = _cam.transform; float k = _dist * 0.0035f * 30f / Mathf.Max(1f, _cam.fieldOfView) * 4f;
                _pivot -= (t.right * dx + t.up * dy) * k * 1.6f;
            }
            if (!overUi && !WtSpreadWheel)
            {
                float w = Input.mouseScrollDelta.y;
                if (Mathf.Abs(w) > 0.01f) _dist = Mathf.Clamp(_dist * Mathf.Pow(0.88f, w), 0.12f, 12f);
            }
            var rot = Quaternion.Euler(_pitch, _yaw, 0);
            _cam.transform.SetPositionAndRotation(_pivot + rot * new Vector3(0, 0, -_dist), rot);
        }

        void FirstPersonUpdate(bool overUi)
        {
            if (Input.GetMouseButton(1)) { _fpYaw += Input.GetAxisRaw("Mouse X") * 3f; _fpPitch = Mathf.Clamp(_fpPitch - Input.GetAxisRaw("Mouse Y") * 3f, -80f, 80f); }
            var fwd = Quaternion.Euler(0, _fpYaw, 0);
            var mv = new Vector3((Input.GetKey(KeyCode.D) ? 1 : 0) - (Input.GetKey(KeyCode.A) ? 1 : 0), 0, (Input.GetKey(KeyCode.W) ? 1 : 0) - (Input.GetKey(KeyCode.S) ? 1 : 0));
            if (GUIUtility.keyboardControl == 0 && mv.sqrMagnitude > 0)
                _fpPos += fwd * mv.normalized * (Input.GetKey(KeyCode.LeftShift) ? Player.RunSpeed : Player.Walk) * 0.5f * Time.deltaTime;
            _fpPos.y = Player.Eye;
            _cam.transform.SetPositionAndRotation(_fpPos, Quaternion.Euler(_fpPitch, _fpYaw, 0));
        }

        /// <summary>The view presets (the donor's WsFocus): 0 face, 1 body, 2 back, 3 side.</summary>
        void Focus(int k)
        {
            SetView(0);
            var head = _boneRest.TryGetValue("Head", out var hp) ? hp : new Vector3(0, 1.5f, 0);
            if (k == 0) { _pivot = head + new Vector3(0, 0.1f, 0); _dist = 1.1f; _yaw = 180f; _pitch = 2f; }
            else if (k == 1) FrameBody();
            else if (k == 2) { FrameBody(); _yaw = 0f; }
            else { FrameBody(); _yaw = 90f; }
        }

        void FrameBody()
        {
            if (!_model) return;
            bool any = false; var b = new Bounds();
            foreach (var r in _model.GetComponentsInChildren<Renderer>(false)) { if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds); }
            if (!any) return;
            _pivot = b.center; _dist = Mathf.Max(0.8f, b.size.y) * 0.62f / Mathf.Tan(15f * Mathf.Deg2Rad); _yaw = 180f; _pitch = 4f;
        }

        void FocusUnder(Vector3 mp)
        {
            if (_hover) { _pivot = _hitWorld; return; }
            if (_collDirty) BakeColliders();
            if (Ray(_cam.ScreenPointToRay(mp), out _, out var w, out _, out _)) _pivot = w;
        }

        // ================================================================ overlay: bones, the brush ring

        readonly List<(LineRenderer l, Transform a, Transform b)> _boneLines = new List<(LineRenderer, Transform, Transform)>();
        LineRenderer _ring; Material _lineMat, _ringMat, _hotMat;

        void BuildOverlay()
        {
            _lineMat = World.Pal.Unlit(new Color(0.95f, 0.75f, 0.25f));
            _ringMat = World.Pal.Unlit(Color.white);
            _hotMat = World.Pal.Unlit(new Color(1f, 0.35f, 0.2f));
            _ring = NewLine("Brush ring", _ringMat, 48, 0.0025f); _ring.loop = true;
        }

        LineRenderer NewLine(string n, Material m, int count, float width)
        {
            var go = new GameObject(n) { layer = OverlayLayer }; var l = go.AddComponent<LineRenderer>();
            l.sharedMaterial = m; l.positionCount = count; l.widthMultiplier = width; l.useWorldSpace = true;
            l.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; l.receiveShadows = false; l.enabled = false; return l;
        }

        void OverlayUpdate()
        {
            // the overlay camera draws with its own projection in the URP stack: keep it the main camera's, or every line and dot
            // lands shrunk toward the middle of the screen (the default 60 degrees against the views' 30 and 74)
            _overCam.fieldOfView = _cam.fieldOfView; _overCam.nearClipPlane = _cam.nearClipPlane; _overCam.farClipPlane = _cam.farClipPlane;
            // bones: a line from each joint to each child joint (the model's whole skeleton, the game's joints and the helpers)
            if (_bonesOn && _model && _boneLines.Count == 0)
                foreach (var t in _model.GetComponentsInChildren<Transform>(true))
                {
                    if (t == _model.transform || t.parent == _model.transform || t.GetComponent<Renderer>()) continue;
                    if (t.parent.GetComponent<Renderer>()) continue;
                    var l = NewLine("Bone " + t.name, _lineMat, 2, 0.006f); _boneLines.Add((l, t.parent, t));
                }
            foreach (var (l, a, b) in _boneLines)
            {
                if (!l) continue;
                bool on = _bonesOn && a && b; l.enabled = on;
                if (on) { l.SetPosition(0, a.position); l.SetPosition(1, b.position); }
            }
            if (!_model && _boneLines.Count > 0) { foreach (var (l, _, _) in _boneLines) if (l) Destroy(l.gameObject); _boneLines.Clear(); }
            // the brush ring where the mouse is, in the tab that has a brush
            float r = _tab == 1 ? WtBrushRadius : LookBrushRadius;
            bool ring = r > 0 && _hover && _view == 0;
            _ring.enabled = ring;
            if (ring)
            {
                var n = _hitNormal.sqrMagnitude > 0.5f ? _hitNormal : -_cam.transform.forward;
                var u = Vector3.Cross(n, Mathf.Abs(n.y) < 0.9f ? Vector3.up : Vector3.right).normalized; var v = Vector3.Cross(n, u);
                for (int i = 0; i < 48; i++) { float a = i / 48f * Mathf.PI * 2f; _ring.SetPosition(i, _hitWorld + n * 0.002f + (u * Mathf.Cos(a) + v * Mathf.Sin(a)) * r); }
                _ring.sharedMaterial = (_tab == 1 && WtInverseNow) || (_tab == PaintTab && _pTool == 1) || (_tab == ShapeTab && _sTool == 2) ? _hotMat : _ringMat;
            }
            PtOverlay();
        }

        void ClearBoneLines() { foreach (var (l, _, _) in _boneLines) if (l) Destroy(l.gameObject); _boneLines.Clear(); }

        // ================================================================ running steps (the donor's CrRun: creator.sh in Git bash)

        sealed class Job { public string title, exe, args, cwd; public Action<int> then; }
        System.Diagnostics.Process _proc; Job _job; float _jobT0;
        readonly ConcurrentQueue<string> _lines = new ConcurrentQueue<string>();
        readonly List<string> _log = new List<string>();
        readonly Queue<Job> _chain = new Queue<Job>();
        bool Busy => _proc != null || _chain.Count > 0;

        static string Unix(string win) { var p = win.Replace('\\', '/'); return p.Length > 1 && p[1] == ':' ? "/" + char.ToLowerInvariant(p[0]) + p.Substring(2) : p; }

        Job Creator(string title, string args, Action<int> then = null) =>
            new Job { title = title, exe = _bash, args = "-c \"cd '" + Unix(Path.Combine(_root, "CharacterWork", "Creator")) + "' && bash creator.sh " + args + "\"", cwd = _root, then = then };

        void Queue(params Job[] jobs)
        {
            if (_root == null) { _status = "No project folder: nothing can run."; return; }
            if (_bash == null) { _status = "Git bash was not found (C:\\Program Files\\Git\\bin\\bash.exe): the steps cannot run."; return; }
            if (!Busy) _stepWarn.Clear();
            foreach (var j in jobs) _chain.Enqueue(j);
            if (_proc == null) NextJob();
        }

        void NextJob()
        {
            if (_chain.Count == 0) return;
            _job = _chain.Dequeue();
            try
            {
                var si = new System.Diagnostics.ProcessStartInfo(_job.exe, _job.args)
                {
                    WorkingDirectory = _job.cwd, UseShellExecute = false, CreateNoWindow = true,
                    // a stdin of its own (closed at once): without one, a Python under the step could not start a program
                    // (WinError 6) and the weights step quietly fell back to bone heat (found 2026-12-03)
                    RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
                    StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
                };
                _proc = new System.Diagnostics.Process { StartInfo = si, EnableRaisingEvents = true };
                _proc.OutputDataReceived += (_, e) => { if (e.Data != null) _lines.Enqueue(e.Data); };
                _proc.ErrorDataReceived += (_, e) => { if (e.Data != null) _lines.Enqueue(e.Data); };
                _proc.Start(); _proc.StandardInput.Close(); _proc.BeginOutputReadLine(); _proc.BeginErrorReadLine();
                _jobT0 = Time.realtimeSinceStartup;
                Log("== " + _job.title);
                _status = _job.title + " ...";
            }
            catch (Exception e) { Log("could not start: " + e.Message); _proc = null; _chain.Clear(); _status = "Could not start " + _job.title + ": " + e.Message; }
        }

        void RunPoll()
        {
            while (_lines.TryDequeue(out var l)) Log(l);
            if (_proc == null || !_proc.HasExited) return;
            _proc.WaitForExit();
            while (_lines.TryDequeue(out var l2)) Log(l2);
            int code = _proc.ExitCode; _proc.Dispose(); _proc = null;
            var j = _job; _job = null;
            Log(string.Format(CultureInfo.InvariantCulture, "== {0}: {1} ({2:0} s)", j.title, code == 0 ? "done" : "FAILED, exit " + code, Time.realtimeSinceStartup - _jobT0));
            _status = j.title + (code == 0 ? ": done." : ": FAILED (exit " + code + "): the log below says why.");
            try { j.then?.Invoke(code); } catch (Exception e) { Debug.LogException(e); }
            if (code != 0) _chain.Clear(); else NextJob();
        }

        /// <summary>The WARNING lines of the steps since the last chain started (a fallback the owner must see).</summary>
        readonly List<string> _stepWarn = new List<string>();

        void Log(string l)
        {
            if (l.IndexOf("WARNING", StringComparison.Ordinal) >= 0 && _stepWarn.Count < 4) _stepWarn.Add(l.Replace("CREATOR ", ""));
            _log.Add(l); if (_log.Count > 400) _log.RemoveRange(0, _log.Count - 400);
            Debug.Log("[Creator] " + l);
        }

        void OnApplicationQuit()
        {
            // a step this Creator started does not outlive it (its own process tree only: taskkill /T on our child's id)
            if (_proc != null && !_proc.HasExited)
                try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("taskkill", "/T /F /PID " + _proc.Id) { CreateNoWindow = true, UseShellExecute = false })?.WaitForExit(5000); }
                catch (Exception e) { Debug.LogException(e); }
        }

        // ================================================================ Post to game

        /// <summary>Your edits into the game: save, rig again (your weights and points laid on), graft the body into the game's
        /// founder (Assets/SLA/Art/Characters/Founder.fbx; the one before is kept in build/game/previous_*), build the player.
        /// Refused while the Unity Editor has the project open or the game is running.</summary>
        void PostToGame()
        {
            if (_root == null) return;
            if (File.Exists(Path.Combine(_root, "Temp", "UnityLockfile"))) { _status = "Close the Unity Editor first: it has the project open (one Unity at a time)."; return; }
            if (GameRunning()) { _status = "Close the game first (a player from Build/SeaLevelAgreement is running): the build replaces it."; return; }
            if (WtDirty && !WtSave()) return;
            if (PtDirty) { _status = "Save the points first (Body tab > Points)."; return; }
            if (_fsetDirty && !FaceSaveTable()) return;
            if (_psetDirty && !AnimSave()) return;
            if (_matDirty && !MatSave()) return;
            if (_pDirty && !PaintSave()) return;
            if (_sDirty && !ShapeSave()) return;
            bool face = FaceInPost;
            var pre = new List<Job>();
            if (_faceMkDirty) pre.Add(FaceSaveMarkersJob());
            pre.Add(Creator("Rig " + _name + " (your weights laid on)", "body " + _name + " rig", c => { if (c == 0) LoadModel(); }));
            Queue(pre.ToArray());
            Queue(face ? Creator("The face and the body into the game's founder", "body " + _name + " face install", c => { if (c == 0) { FaceLoadMarkers(); FaceLoadModel(); if (_tab >= FaceTab) FaceEnter(); } })
                       : Creator("Into the game's founder", "body " + _name + " game install"),
                  new Job { title = "Build the game", exe = _bash, args = "-c \"cd '" + Unix(_root) + "' && bash Tools/sla.sh build\"", cwd = _root,
                            then = c => { if (c == 0) _posted = DateTime.Now.ToString("HH:mm", CultureInfo.InvariantCulture); } });
        }
        string _posted;

        bool GameRunning()
        {
            string want = Path.Combine(_root, "Build", "SeaLevelAgreement");
            foreach (var p in System.Diagnostics.Process.GetProcessesByName("SeaLevelAgreement"))
            {
                try { var f = p.MainModule?.FileName; if (f != null && f.StartsWith(want, StringComparison.OrdinalIgnoreCase)) return true; }
                catch (Exception) { }
            }
            return false;
        }

        void PlayGame()
        {
            string exe = Path.Combine(_root, "Build", "SeaLevelAgreement", "SeaLevelAgreement.exe");
            if (!File.Exists(exe)) { _status = "No game build yet: Post to game builds it."; return; }
            if (GameRunning()) { _status = "The game is already running."; return; }
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(exe) });
            _status = "The game is starting: test the founder there.";
        }

        // ================================================================ the profile's steps (Body tab)

        static readonly string[] BodySteps = { "import", "points", "rig", "game" };
        static readonly string[] BodyStepLabel = { "Import", "Points", "Rig + weights", "Into the game" };
        static readonly string[] BodyStepSay =
        {
            "The Tripo model (source/) welded into one skin with its clothes (role labels), the headset and badge kept rigid, at the game's scale.",
            "The skeleton's landmarks, guessed from the mesh. Place them by hand below (Points): the joints land there.",
            "The sauna game's skeleton + the game's joints, weighted by Voxel Heat Diffuse (bone heat if the add-on is missing), then your saved weights laid on.",
            "The body's weights and joints grafted into the game's founder (the face, eyes and gear from the forge). Post to game does this with install.",
        };

        string StepState(string step)
        {
            try
            {
                var p = Path.Combine(_dir, "profile.json"); if (!File.Exists(p)) return "";
                var j = Json.Parse(File.ReadAllText(p));
                if (!j.Has("steps")) return "";
                var st = j.Obj("steps"); if (!st.ContainsKey(step)) return "";
                var s = st[step]; string at = s.S("at"); return s.S("status") + (at.Length > 0 ? "  " + at.Replace('T', ' ') : "");
            }
            catch (Exception) { return "?"; }
        }

        // ================================================================ the panel

        GUIStyle _sPanel, _sBtn, _sOn, _sHead, _sTitle, _sSmall, _sWarn, _sLog, _sSave;
        Texture2D _tPanel;

        void Styles()
        {
            if (_sPanel != null) return;
            Texture2D T(Color c) { var t = new Texture2D(1, 1); t.SetPixel(0, 0, c); t.Apply(); return t; }
            var font = Font.CreateDynamicFontFromOSFont(new[] { "Segoe UI", "Arial" }, 15);
            _tPanel = T(new Color(0.12f, 0.125f, 0.14f, 0.95f));
            _sPanel = new GUIStyle { normal = { background = _tPanel } };
            _sBtn = new GUIStyle(GUI.skin.button) { font = font, fontSize = 14, padding = new RectOffset(8, 8, 4, 4) };
            _sBtn.normal.background = T(new Color(0.24f, 0.25f, 0.28f)); _sBtn.hover.background = T(new Color(0.32f, 0.33f, 0.37f)); _sBtn.active.background = T(new Color(0.42f, 0.36f, 0.22f));
            _sBtn.normal.textColor = _sBtn.hover.textColor = _sBtn.active.textColor = new Color(0.92f, 0.92f, 0.92f);
            _sBtn.onNormal.background = _sBtn.onHover.background = _sBtn.onActive.background = T(new Color(0.55f, 0.42f, 0.16f));
            _sBtn.onNormal.textColor = _sBtn.onHover.textColor = _sBtn.onActive.textColor = Color.white;
            _sOn = new GUIStyle(_sBtn); _sOn.normal.background = T(new Color(0.55f, 0.42f, 0.16f)); _sOn.hover.background = _sOn.normal.background; _sOn.normal.textColor = Color.white;
            _sSave = new GUIStyle(_sBtn); _sSave.normal.background = T(new Color(0.18f, 0.45f, 0.26f)); _sSave.hover.background = T(new Color(0.22f, 0.55f, 0.31f));
            _sHead = new GUIStyle(GUI.skin.label) { font = font, fontSize = 15, fontStyle = FontStyle.Bold, normal = { textColor = new Color(1f, 0.86f, 0.55f) } };
            _sTitle = new GUIStyle(_sHead) { fontSize = 19, normal = { textColor = Color.white } };
            _sSmall = new GUIStyle(GUI.skin.label) { font = font, fontSize = 13, wordWrap = true, normal = { textColor = new Color(0.82f, 0.83f, 0.85f) } };
            _sWarn = new GUIStyle(_sSmall) { normal = { textColor = new Color(1f, 0.55f, 0.4f) } };
            _sLog = new GUIStyle(_sSmall) { fontSize = 11, wordWrap = false, normal = { textColor = new Color(0.7f, 0.75f, 0.7f) } };
        }

        float Slider(string label, float v, float min, float max, string fmt)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, _sSmall, GUILayout.Width(92));
            v = GUILayout.HorizontalSlider(v, min, max, GUILayout.Width(170));
            GUILayout.Label(v.ToString(fmt, CultureInfo.InvariantCulture), _sSmall, GUILayout.Width(64));
            GUILayout.EndHorizontal();
            return v;
        }

        void OnGUI()
        {
            Styles();
            float s = Screen.height / 1080f; GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1));
            float W = Screen.width / s;
            ViewBar(W);
            if (_hideUi) { GUI.Label(new Rect(12, 8, 400, 24), "H: show the panel", _sSmall); return; }
            GUI.Box(new Rect(0, 0, PanelW, 1080), GUIContent.none, _sPanel);
            GUILayout.BeginArea(new Rect(12, 8, PanelW - 22, 1064));
            GUILayout.Label("Character Creator", _sTitle);
            GUILayout.Label(_kind + " / " + _name + (_modelFile.Length > 0 ? "   (" + Path.GetFileName(_modelFile) + ")" : ""), _sSmall);
            if (_warn.Length > 0) GUILayout.Label(_warn, _sWarn);
            int t = GUILayout.SelectionGrid(_tab, Tabs, 4, _sBtn, GUILayout.Height(56));
            if (t != _tab) SetTab(t);
            _scroll = GUILayout.BeginScrollView(_scroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar, GUILayout.Height(620));   // leaves the footer room for the step log, a warning and Post
            if (_tab == 0) BodyGui(); else if (_tab == 1) WtGui(); else if (_tab == 2) PreviewGui(); else if (_tab == FaceTab) FaceGui(); else if (_tab == AnimTab) AnimGui(); else if (_tab == MatTab) MatGui(); else if (_tab == PaintTab) PaintGui(); else ShapeGui();
            GUILayout.EndScrollView();
            FooterGui();
            GUILayout.EndArea();
        }

        void SetTab(int t)
        {
            if (t == _tab) return;
            bool wasF = _tab >= FaceTab, isF = t >= FaceTab;   // (the Face tab and the ones after it show the whole founder)
            if (wasF && !isF) FaceLeave();
            _tab = t; _poseDirty = true;
            if (isF && !wasF) FaceEnter();
            if (_tab == FaceTab) FocusFace();
            else if (_tab == AnimTab || (_tab >= MatTab && !(wasF && _pivot.y > 0.3f))) { SetView(0); _pivot = new Vector3(0, 0.95f, 0); _dist = 4.2f; _yaw = 150f; _pitch = 6f; }
            if (_tab != PaintTab && _tab != ShapeTab && _fCol) _fCol.enabled = false; else if (_fCol) _fCol.enabled = true;
        }

        void ViewBar(float W)
        {
            GUILayout.BeginArea(new Rect(W - 556, 6, 550, 34));
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Blender view", _view == 0 ? _sOn : _sBtn, GUILayout.Width(110))) SetView(0);
            if (GUILayout.Button("First person", _view == 1 ? _sOn : _sBtn, GUILayout.Width(106))) { SetView(1); _fpPos = new Vector3(0, Player.Eye, 2.4f); _fpYaw = 180f; _fpPitch = 8f; }
            if (GUILayout.Button("Face", _sBtn)) Focus(0);
            if (GUILayout.Button("Front", _sBtn)) Focus(1);
            if (GUILayout.Button("Side", _sBtn)) Focus(3);
            if (GUILayout.Button("Back", _sBtn)) Focus(2);
            if (GUILayout.Button("Bones", _bonesOn ? _sOn : _sBtn)) _bonesOn = !_bonesOn;
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        void PoseGui()
        {
            GUILayout.Label("The game's poses (FounderActor, as in play)", _sHead);
            if (_actor == null) { GUILayout.Label("No poses: the model has no rig yet (run Rig), or lacks joints the game drives.", _sSmall); return; }
            int p = GUILayout.SelectionGrid(_pose, Poses, 3, _sBtn);
            if (p != _pose) { _pose = p; _poseDirty = true; }
            bool m = GUILayout.Toggle(_moving, " Moving (the game's motion at speed: no painting while it runs)");
            if (m != _moving) { _moving = m; _poseDirty = true; }
            if (!_moving && (_pose == 2 || _pose == 3 || _pose == 7 || _pose == 8))
            { float ph = Slider("Step", _phase, 0f, Mathf.PI * 2f, "0.00"); if (Mathf.Abs(ph - _phase) > 1e-4f) { _phase = ph; _poseDirty = true; } }
            float a = Slider("Look up/down", _aim, -60f, 70f, "0°"); if (Mathf.Abs(a - _aim) > 1e-3f) { _aim = a; _poseDirty = true; }
            float tr = Slider("Head turn", _turn, -100f, 100f, "0°"); if (Mathf.Abs(tr - _turn) > 1e-3f) { _turn = tr; _poseDirty = true; }
        }

        void PreviewGui()
        {
            GUILayout.Space(6);
            PoseGui();
            GUILayout.Space(8);
            GUILayout.Label("Views", _sHead);
            GUILayout.Label("Blender view: right mouse orbits, middle mouse pans, the wheel zooms, F turns round the point under the mouse, the buttons at the top right frame the face, front, side and back. Tab switches views.", _sSmall);
            GUILayout.Label("First person: the founder as another player sees him (the game's eye height " + Player.Eye.ToString("0.00", CultureInfo.InvariantCulture) + " m and field of view 74°). Right mouse looks, WASD walks, Shift runs.", _sSmall);
            GUILayout.Label("B: the bones.  H: hide this panel.", _sSmall);
        }

        void BodyGui()
        {
            GUILayout.Space(6);
            if (_kind != "body") { GUILayout.Label("Not a body.", _sSmall); return; }
            GUILayout.Label("Steps", _sHead);
            for (int i = 0; i < BodySteps.Length; i++)
            {
                string st = StepState(BodySteps[i]);
                GUILayout.BeginHorizontal();
                GUILayout.Label(BodyStepLabel[i], _sHead, GUILayout.Width(130));
                GUILayout.Label(st.Length > 0 ? st : "not run", st.StartsWith("stale", StringComparison.Ordinal) ? _sWarn : _sSmall, GUILayout.Width(150));
                GUI.enabled = !Busy && _root != null;
                string step = BodySteps[i];
                if (GUILayout.Button("Run", _sBtn, GUILayout.Width(62)))
                    Queue(Creator(BodyStepLabel[i] + " (" + _name + ")", "body " + _name + " " + step, c => { if (c == 0 && step != "game") LoadModel(); }));
                GUI.enabled = true;
                GUILayout.EndHorizontal();
                GUILayout.Label(BodyStepSay[i], _sSmall);
            }
            GUILayout.Space(8);
            PtGui();
        }

        void FooterGui()
        {
            GUILayout.Space(6);
            if (_status.Length > 0) GUILayout.Label(_status, _sSmall);
            foreach (var w in _stepWarn) GUILayout.Label(w, _sWarn);
            if (_job != null) GUILayout.Label(string.Format(CultureInfo.InvariantCulture, "Running: {0}  {1:0} s{2}", _job.title, Time.realtimeSinceStartup - _jobT0, _chain.Count > 0 ? "  (then " + _chain.Count + " more)" : ""), _sHead);
            int from = Mathf.Max(0, _log.Count - 6);
            for (int i = from; i < _log.Count; i++) GUILayout.Label(_log[i].Length > 90 ? _log[i].Substring(0, 90) + "…" : _log[i], _sLog);
            GUILayout.FlexibleSpace();
            GUILayout.BeginHorizontal();
            GUI.enabled = !Busy && _root != null && _kind == "body";
            if (GUILayout.Button("Post to game  ›", _sSave, GUILayout.Height(36))) PostToGame();
            GUI.enabled = !Busy && _root != null;
            if (GUILayout.Button("Play the game", _sBtn, GUILayout.Height(36), GUILayout.Width(130))) PlayGame();
            GUI.enabled = true;
            GUILayout.EndHorizontal();
            GUILayout.Label(_posted != null ? "Posted at " + _posted + ": the game has your founder. Play the game to test him."
                : "Post to game: save, rig again with your weights and points, graft into the game's founder with your face, expressions, motions and holds, build the player (a few minutes; the Unity Editor closed).", _sSmall);
        }
    }
}
