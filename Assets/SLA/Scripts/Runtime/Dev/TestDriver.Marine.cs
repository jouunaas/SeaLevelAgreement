using System.Collections;
using SLA.Game;
using SLA.Net;
using SLA.Sim;
using SLA.UI;
using UnityEngine;

namespace SLA.Dev
{
    public sealed partial class TestDriver
    {
        IEnumerator MarinePreview()
        {
            yield return WaitFor(() => G.Playing && P, 10);
            if (!Check("preview_player", G.Playing && P)) yield break;
            P.Scripted = true;
            Log("INFO preview fixture: open ocean with an installed desktop PC and nearby salvage");
            G.Sim.StartBusiness();
            G.Sim.W.Flags |= (int)HarbourFlags.AtSea;
            G.Sim.W.Startup.DepartedAt = G.Sim.W.SimTime;
            G.Sim.W.Startup.NextDrift = 5000;
            G.Sim.W.Hardware[(int)HardwareKind.Computer] = new HardwareWire
                { State = HardwareState.Placed, DeckPosition = new Vector2(.55f, -2.4f) };
            G.Sim.W.Hardware[(int)HardwareKind.Table] = new HardwareWire
                { State = HardwareState.Placed, DeckPosition = new Vector2(.55f, -2.4f) };
            G.Sim.W.Hardware[(int)HardwareKind.Laptop] = new HardwareWire { State = HardwareState.Placed };
            G.Sim.W.Startup.LaptopOpened = true;
            G.Sim.W.Startup.ManualCompleted = 1;
            yield return WaitFor(() => G.H.AtSea && G.ArrivalFade == 0, 5);
            Check("stylized_water_material", World.Look.I.Ocean.Stylized);
            P.Teleport(OnDeck(-.35f, 4.65f), -35);
            P.Pitch = 1;
            yield return null;
            HudRecorder.Save(P.Cam, "open_ocean", () => G.Hud.Draw());

            var camera = new GameObject("Marine preview camera").AddComponent<Camera>();
            camera.CopyFrom(P.Cam);
            camera.enabled = false;
            camera.farClipPlane = P.Cam.farClipPlane;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.028f, .29f, .34f);
            World.Look.I.ConfigureCamera(camera);
            yield return null;
            var swimmers = G.GetComponentsInChildren<Transform>();
            Transform sample = null;
            int animated = 0;
            foreach (var swimmer in swimmers)
            {
                if (!swimmer.name.StartsWith("Fish") || !swimmer.name.EndsWith("swimmer")) continue;
                if (swimmer.GetComponentInChildren<Animator>()) animated++;
                if (!sample) sample = swimmer;
            }
            if (Check("fish_animation_imported", animated == 18 && sample, $"{animated} animated swimmers"))
            {
                camera.transform.position = sample.position + new Vector3(1.7f, -.34f, -.4f);
                camera.transform.LookAt(sample.position);
                Capture.Shot(camera, "fish_school");
            }
            for (int seconds = 0; seconds < G.T.sharkInterval; seconds++)
            {
                G.Sim.W.Startup.DepartedAt = G.Sim.W.SimTime - seconds;
                if (MarineLife.SharkAge(G.T, G.Sim.W) > 9) break;
            }
            yield return null;
            yield return null;
            var shark = G.transform.Find("Shark swimmer");
            if (Check("shark_pass", shark && shark.gameObject.activeSelf && shark.GetComponentInChildren<Animator>()))
            {
                camera.transform.position = shark.position + new Vector3(4.4f, -1.35f, 2.8f);
                camera.transform.LookAt(shark.position + Vector3.up * .32f);
                Capture.Shot(camera, "shark_pass");
            }
            Destroy(camera.gameObject);

            // The seeded pickups enter the same hand interaction and host validation as natural drift.
            P.Teleport(new Vector3(1.05f, G.W.Sea - 1.25f, 6.85f), 0);
            for (int i = 0; i < 2; i++)
            {
                var kind = i == 0 ? DriftKind.Planks : DriftKind.Gpu;
                G.Sim.W.Startup.Drift[i] = new DriftWire
                    { Kind = kind, GpuTier = 3, Id = (short)(91 + i), Position = new Vector2(1.05f, 8.15f) };
                yield return null;
                var item = G.W.Startup.Drift[i];
                Face(new Vector3(item.Position.x, World.Look.I.Ocean.HeightAt(item.Position.x, item.Position.y) + .1f, item.Position.y));
                yield return null;
                yield return PressUse();
                byte expected = i == 0 ? SalvageInventory.Planks : SalvageInventory.Gpu(3);
                if (!Check("salvage_pickup_" + i, SalvageInventory.Stack(G.W, G.Me, i + 1).Kind == expected,
                    $"aimed at {Target()} from {Fmt(P.EyePos)}, {P.Prompt}")) yield break;
            }
            yield return Press(input => { input.HotbarKey = 1; return input; });
            P.Teleport(OnDeck(1.08f, -4.46f), 0);
            Face(G.H.SalvageBarrel.position + Vector3.up * .55f);
            yield return null;
            Shot("barrel_inspect", true);
            yield return PressUse();
            if (!Check("barrel_open", G.BarrelOpen, P.Prompt)) yield break;
            G.Act(new MAct { Verb = Verb.StoreSalvage });
            yield return null;
            if (!Check("barrel_deposit", SalvageInventory.Stock(G.W, SalvageInventory.Planks) == G.T.planksPerPickup &&
                SalvageInventory.Stack(G.W, G.Me, 1).Kind == 0)) yield break;
            Shot("barrel_storage", true);
            G.Act(new MAct { Verb = Verb.TakeSalvage, A = SalvageInventory.Planks });
            yield return null;
            if (!Check("barrel_withdraw", SalvageInventory.Stock(G.W, SalvageInventory.Planks) == 0 &&
                SalvageInventory.Stack(G.W, G.Me, 1).Count == G.T.planksPerPickup)) yield break;
            G.BarrelOpen = false;
            yield return Press(input => { input.HotbarKey = 2; return input; });
            P.Teleport(OnDeck(.74f, -1.08f), 180);
            yield return null;
            var pc = G.H.Float.TransformPoint(HardwarePosition(HardwareKind.Computer) - Vector3.up * (G.W.FloatY - .22f));
            Face(pc);
            yield return null;
            Shot("upgrade_pc", true);
            if (!Check("upgrade_pc_hover", P.Prompt?.StartsWith("UPGRADE PC") == true,
                $"{Target()}, {P.Prompt}, selected {SalvageInventory.Stack(G.W, G.Me).Kind}")) yield break;
            yield return Press(input => { input.PlaceClick = true; return input; });
            Check("upgrade_pc_installed", G.W.Startup.PcGpuTier == 3 && SalvageInventory.Stack(G.W, G.Me, 2).Count == 0);
            Shot("upgraded_pc", true);
        }
    }
}
