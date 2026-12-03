# Corrections for NUP TOOL_GUIDE.md / TOOL_CATALOG.md (verified before applying)

1. MokkiWeekend sauna.ps1 (verified 2026-12-02 by reading Tools/sauna.ps1):
   actions are build|play|capture|test-coop|benchmark only. No -Hidden, no goal. -saunaOffscreen/-saunaMute removed
   in commit 8da683d (2026-11-23, poker prototype cleanup). capture = sauna-modes.ps1 demo-capture -MainPlayer per mode
   (visible windows). test-coop = host + 1 client (2 processes). Old offscreen capture code recoverable:
   git show 8da683d^:Assets/Mokki/Scripts/Gameplay/SaunaPokerCapture.cs.
   TOOL_GUIDE lines 124-125 (sauna.ps1 -Hidden, goal) and line 140 (benchmark -Hidden) are stale.
2. Multiplayer backbones (survey): all three donors = vendored Mirror, message-only (no NetworkIdentity/SyncVar).
   Thal Session.cs 1316 (thal-coop-18, snapshot interp ~30 Hz, rejoin id, coopdrop test); MoneyBin Session.cs 677
   (hidden coop: Tools/coop_hidden.sh host+guest+late joiner, -batchmode -binOffscreen -binMute -binNoSteam);
   MW SaunaNet.cs 916 (Telepathy 7790, rule views as JSON). Not in TOOL_GUIDE at all -> add a "Networking" section.
3. MokkiWeekend PropForge writes/reads MKM2 (mk_lib.py:412 writes b"MKM2"; EnvMesh.cs:21 requires MKM2), but mk_lib docstrings,
   EnvMesh comment and TOOL_GUIDE line 59 say MKM1. Its axis map is (x, z, y) with flipped winding, unlike other donors (-x, z, -y).
4. BIC flush_exports() lives in Tools/Forge/forge_b_lib.py:397 (export_fbx :392, G_YUP :389), not forge_kit.py;
   forge_kit_lib.export (:318) still uses bake_space_transform. <Name>.materials.json sits beside each FBX in Assets/BIC/Models.
   TOOL_GUIDE line 55 attributes flush_exports to the forge_kit run.
5. Only absolute path in prop tools: MoneyBin/Tools/PropPaint/paint.py:26 BLENDER. Blender 5.2 folder = only python+scripts (stale/partial); exe = 5.1.2 (verified --version 2026-12-02).
6. No donor makes simplified colliders (Thal destroys, MoneyBin convex render mesh, Mokki/BIC none). SLA adds COL_* convention.
