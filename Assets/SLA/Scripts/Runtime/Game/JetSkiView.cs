using SLA.Audio;
using SLA.Net;
using SLA.Sim;
using SLA.Water;
using SLA.World;
using UnityEngine;

namespace SLA.Game
{
    [DefaultExecutionOrder(25)]
    public sealed class JetSkiView : MonoBehaviour
    {
        SlaGame _game;
        Transform _model, _bars, _nozzle;
        Quaternion _barsRest;
        Interactable _interaction;
        AudioSource _motor;
        float _nextWake;
        bool _brokeSurface;

        public void Build(SlaGame game)
        {
            _game = game;
            _model = HarbourBuilder.Prop("JetSki", transform, Vector3.zero, 0, root =>
            {
                HarbourBuilder.Box(root, "Hull", Vector3.zero, new Vector3(1.05f, .43f, 2.64f), Pal.Cream, false);
                HarbourBuilder.Box(root, "Cowl", new Vector3(0, .34f, .53f), new Vector3(.66f, .38f, 1.15f), Pal.Interact, false);
                HarbourBuilder.Box(root, "Seat", new Vector3(0, .37f, -.4f), new Vector3(.44f, .23f, 1.05f), Pal.Rubber, false);
                HarbourBuilder.Box(root, "Handlebars", new Vector3(0, .77f, .45f), new Vector3(.82f, .07f, .12f), Pal.SteelDark, false);
            });
            _bars = PropLibrary.Find(_model, "Steering");
            if (_bars) _barsRest = _bars.localRotation;
            _nozzle = PropLibrary.Socket(_model, "Jet");
            _interaction = HarbourBuilder.MakeInteract(_model, Interactable.K.JetSki, 0,
                new Vector3(0, .26f, 0), new Vector3(1.26f, 1.14f, 2.92f));
            if (!Args.Automated)
            {
                _motor = _model.gameObject.AddComponent<AudioSource>();
                _motor.clip = Synth.Get("jetski");
                _motor.loop = true;
                _motor.playOnAwake = false;
                _motor.spatialBlend = 1;
                _motor.minDistance = 2f;
                _motor.maxDistance = 65f;
                _motor.dopplerLevel = .8f;
            }
            _model.gameObject.SetActive(false);
        }

        public static Pose HullPose(in WorldWire world, Tuning tuning, Layout layout, float lead)
        {
            var ski = world.JetSki;
            if (lead > 0 && ski.State == JetSkiState.Afloat)
            {
                var ahead = ski.Position + ski.Velocity * lead;
                float futureYaw = ski.Yaw + ski.YawRate * lead;
                if (JetSki.Fits(layout, world.Startup.DeckWings, ahead, futureYaw))
                {
                    ski.Position = ahead;
                    ski.Yaw = futureYaw;
                }
            }
            var forward = JetSki.Forward(ski.Yaw);
            var right = JetSki.Right(ski.Yaw);
            float height = Height(ski.Position, world.Sea);
            float fore = Height(ski.Position + forward * .9f, world.Sea);
            float aft = Height(ski.Position - forward * .9f, world.Sea);
            float port = Height(ski.Position - right * .46f, world.Sea);
            float starboard = Height(ski.Position + right * .46f, world.Sea);
            float pitch = Mathf.Clamp(Mathf.Atan2(aft - fore, 1.8f) * Mathf.Rad2Deg, -12, 12) -
                Mathf.Clamp01(Vector2.Dot(ski.Velocity, forward) / tuning.jetSkiTopSpeed) * 5.5f;
            float bank = Mathf.Clamp(Mathf.Atan2(starboard - port, .92f) * Mathf.Rad2Deg - ski.YawRate * .19f, -23, 23);
            if (ski.State == JetSkiState.Surfacing)
            {
                height += JetSki.DeliveryHeight(ski.DeliveryTime, tuning.jetSkiDeliverySeconds);
                float phase = ski.DeliveryTime / tuning.jetSkiDeliverySeconds;
                bank += Mathf.Sin(phase * 5f * Mathf.PI) * (1f - phase) * 16f;
                pitch -= 10f * (1f - phase);
            }
            return new Pose(new Vector3(ski.Position.x, height, ski.Position.y), Quaternion.Euler(pitch, ski.Yaw, bank));
        }

        static float Height(Vector2 at, float sea) =>
            Look.I && Look.I.Ocean ? Look.I.Ocean.HeightAt(at.x, at.y) : sea;

        public static Vector3 RiderFeet(Pose hull) =>
            hull.position + hull.rotation * new Vector3(0, .10f, -.34f);

        void LateUpdate()
        {
            if (_model == null) return;
            var world = _game.W;
            var ski = world.JetSki;
            bool visible = _game.Playing && Startup.AtSea(world) && ski.State != JetSkiState.Unowned;
            _model.gameObject.SetActive(visible);
            if (!visible) return;

            var pose = _game.JetSkiPose;
            _model.SetPositionAndRotation(pose.position, pose.rotation);
            if (_bars) _bars.localRotation = _barsRest * Quaternion.Euler(0, ski.Steering * 19f, 0);
            _interaction.gameObject.SetActive(ski.State == JetSkiState.Afloat);
            if (ski.State == JetSkiState.Surfacing)
            {
                float phase = ski.DeliveryTime / _game.T.jetSkiDeliverySeconds;
                if (phase < .58f) _brokeSurface = false;
                else if (!_brokeSurface)
                {
                    _brokeSurface = true;
                    WaterDisturbances.Ring(pose.position, .92f, .10f, 2.65f, .64f, 2.6f);
                    Synth.Play("splash", pose.position, .8f);
                }
                return;
            }

            float speed = ski.Velocity.magnitude;
            float load = Mathf.Clamp01(speed / _game.T.jetSkiTopSpeed);
            if (_motor)
            {
                if (ski.Rider >= 0)
                {
                    if (!_motor.isPlaying) _motor.Play();
                    _motor.pitch = Mathf.Lerp(.76f, 2.3f, load);
                    _motor.volume = Mathf.Lerp(.20f, .52f, load);
                }
                else if (_motor.isPlaying) _motor.Stop();
            }
            if (speed < 1.4f || Time.time < _nextWake) return;
            var stern = _nozzle ? _nozzle.position : pose.position + pose.rotation * new Vector3(0, 0, -1.32f);
            WaterDisturbances.Ring(stern, Mathf.Lerp(.37f, .78f, load), .028f * load, 2f, .12f + .47f * load, 2.1f);
            _nextWake = Time.time + Mathf.Lerp(.21f, .085f, load);
        }
    }
}
