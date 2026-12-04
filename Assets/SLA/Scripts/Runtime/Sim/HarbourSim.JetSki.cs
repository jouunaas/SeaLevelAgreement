using System;
using SLA.World;
using UnityEngine;

namespace SLA.Net
{
    public enum JetSkiState : byte { Unowned, Surfacing, Afloat }

    [Serializable]
    public struct JetSkiWire
    {
        public JetSkiState State;
        public sbyte Rider;
        public Vector2 Position, Velocity;
        public float Yaw, YawRate, Steering, DeliveryTime;
    }
}

namespace SLA.Sim
{
    using Net;

    public static class JetSki
    {
        public const string ShopId = "jetski";
        const float HalfWidth = .58f, HalfLength = 1.46f, RaftClearance = .12f;
        public const float BoardingReach = 3.0f;
        public static bool Riding(in WorldWire w, sbyte player) =>
            player >= 0 && w.JetSki.State == JetSkiState.Afloat && w.JetSki.Rider == player;

        public static Vector2 Forward(float yaw) => new(Mathf.Sin(yaw * Mathf.Deg2Rad), Mathf.Cos(yaw * Mathf.Deg2Rad));
        public static Vector2 Right(float yaw)
        {
            var forward = Forward(yaw);
            return new Vector2(forward.y, -forward.x);
        }

        public static float DeliveryHeight(float seconds, float duration)
        {
            float phase = Mathf.Clamp01(seconds / duration);
            if (phase <= .62f) return Mathf.SmoothStep(-2.6f, 0, phase / .62f);
            float bounce = (phase - .62f) / .38f;
            return Mathf.Sin(bounce * 3 * Mathf.PI) * .27f * (1f - bounce) * (1f - bounce);
        }

        public static Vector3 BoardingPoint(in WorldWire w)
        {
            var seat = w.JetSki.Position - Forward(w.JetSki.Yaw) * .35f;
            return new Vector3(seat.x, w.Sea + .48f, seat.y);
        }

        public static bool CanRecall(Layout l, in WorldWire w) =>
            w.JetSki.State == JetSkiState.Afloat && w.JetSki.Rider < 0 &&
            Vector2.Distance(w.JetSki.Position, l.JetSkiMooring) > 5f;

        public static bool Fits(Layout l, byte wings, Vector2 position, float yaw)
        {
            if (Overlaps(Vector2.zero, new Vector2(l.FloatHalfX, l.FloatHalfZ))) return false;
            for (int side = 0; side < 2; side++)
            {
                if ((wings & (1 << side)) == 0) continue;
                var center = new Vector2((side == 0 ? -1 : 1) * (l.FloatHalfX + l.ExpansionWidth * .5f), 0);
                if (Overlaps(center, new Vector2(l.ExpansionWidth * .5f, l.ExpansionHalfLength))) return false;
            }
            return true;

            bool Overlaps(Vector2 center, Vector2 half)
            {
                half += Vector2.one * RaftClearance;
                var delta = position - center;
                var f = Forward(yaw);
                var r = new Vector2(f.y, -f.x);
                float fx = Mathf.Abs(f.x), fz = Mathf.Abs(f.y);
                return Mathf.Abs(delta.x) < half.x + HalfLength * fx + HalfWidth * fz &&
                    Mathf.Abs(delta.y) < half.y + HalfLength * fz + HalfWidth * fx &&
                    Mathf.Abs(Vector2.Dot(delta, f)) < HalfLength + half.x * fx + half.y * fz &&
                    Mathf.Abs(Vector2.Dot(delta, r)) < HalfWidth + half.x * fz + half.y * fx;
            }
        }
    }

    public sealed partial class HarbourSim
    {
        double _jetSkiInputUntil;
        Vector2 _jetSkiInput;
        bool _jetSkiDrift;

        bool AtEquipmentTerminal(sbyte p) =>
            Vector3.Distance(Eye(p), L.OnFloat(L.Terminal, W.FloatY) + Vector3.up) <= 3.2f;

        void OrderJetSki()
        {
            W.JetSki = new JetSkiWire
            {
                State = JetSkiState.Surfacing, Position = L.JetSkiMooring, Rider = -1,
            };
            _jetSkiInputUntil = 0;
        }

        void BoardJetSki(sbyte p)
        {
            if (Busy() || !Startup.AtSea(W) || W.JetSki.State != JetSkiState.Afloat || W.JetSki.Rider >= 0 ||
                W.JetSki.Velocity.sqrMagnitude > 9f || !Players.TryGetValue(p, out var player) ||
                (player.Flags & (PFlags.Winching | PFlags.Crane)) != 0 ||
                HeldBy(p) >= 0 || DataCenter.Held(W, p) >= 0 ||
                Vector3.Distance(Eye(p), JetSki.BoardingPoint(W)) > JetSki.BoardingReach) return;
            W.JetSki.Rider = p;
            _jetSkiInputUntil = 0;
        }

        void LeaveJetSki(sbyte p)
        {
            if (!JetSki.Riding(W, p)) return;
            W.JetSki.Rider = -1;
            _jetSkiInputUntil = 0;
        }

        void DriveJetSki(sbyte p, MAct action)
        {
            if (!JetSki.Riding(W, p) || !float.IsFinite(action.V.x) || !float.IsFinite(action.V.z)) return;
            _jetSkiInput = new Vector2(Mathf.Clamp(action.V.x, -1, 1), Mathf.Clamp(action.V.z, -1, 1));
            _jetSkiDrift = action.A == 1;
            _jetSkiInputUntil = Real + .25;
        }

        void StepJetSki(float dt)
        {
            ref var ski = ref W.JetSki;
            if (ski.State == JetSkiState.Unowned) return;
            if (ski.State == JetSkiState.Surfacing)
            {
                ski.DeliveryTime = Mathf.Min(T.jetSkiDeliverySeconds, ski.DeliveryTime + dt);
                if (ski.DeliveryTime >= T.jetSkiDeliverySeconds)
                {
                    ski.State = JetSkiState.Afloat;
                    Ev(EventKind.Toast, -1, 0, default, "JET SKI READY BESIDE THE RAFT");
                }
                return;
            }

            bool driving = ski.Rider >= 0 && Real < _jetSkiInputUntil;
            var input = driving ? _jetSkiInput : Vector2.zero;
            bool drifting = driving && _jetSkiDrift;
            bool unattended = ski.Rider < 0;
            float speed = ski.Velocity.magnitude;
            float steeringAuthority = Mathf.Clamp01(speed / 5f + Mathf.Abs(input.y) * .32f);
            float direction = Vector2.Dot(ski.Velocity, JetSki.Forward(ski.Yaw)) < -.35f || (speed < .35f && input.y < 0) ? -1f : 1f;
            float desiredTurn = input.x * T.jetSkiTurnRate * steeringAuthority * direction;
            ski.YawRate = Mathf.MoveTowards(ski.YawRate, desiredTurn, T.jetSkiTurnRate * 4.5f * dt);
            ski.Steering = Mathf.MoveTowards(ski.Steering, input.x, 6f * dt);
            float yaw = Mathf.Repeat(ski.Yaw + ski.YawRate * dt, 360f);
            if (JetSki.Fits(L, W.Startup.DeckWings, ski.Position, yaw)) ski.Yaw = yaw;

            var forward = JetSki.Forward(ski.Yaw);
            var right = JetSki.Right(ski.Yaw);
            float along = Vector2.Dot(ski.Velocity, forward);
            float side = Vector2.Dot(ski.Velocity, right);
            float grip = drifting ? T.jetSkiDriftGrip : T.jetSkiGrip;
            side *= Mathf.Exp(-(unattended ? 7f : grip) * dt);
            if (Mathf.Abs(input.y) > .01f)
            {
                float target = input.y * (input.y > 0 ? T.jetSkiTopSpeed : T.jetSkiReverseSpeed);
                float power = input.y * along < 0 ? 1.7f : 1f;
                along = Mathf.MoveTowards(along, target, T.jetSkiAcceleration * power * dt);
            }
            else along *= Mathf.Exp(-(unattended ? 3.2f : .65f) * dt);

            var velocity = Vector2.ClampMagnitude(forward * along + right * side, T.jetSkiTopSpeed);
            if (velocity.sqrMagnitude < .0004f) velocity = Vector2.zero;
            var next = ski.Position + velocity * dt;
            if (JetSki.Fits(L, W.Startup.DeckWings, next, ski.Yaw)) ski.Position = next;
            else
            {
                var slide = new Vector2(next.x, ski.Position.y);
                if (JetSki.Fits(L, W.Startup.DeckWings, slide, ski.Yaw)) ski.Position = slide;
                else velocity.x = 0;
                slide = new Vector2(ski.Position.x, next.y);
                if (JetSki.Fits(L, W.Startup.DeckWings, slide, ski.Yaw)) ski.Position = slide;
                else velocity.y = 0;
            }
            ski.Velocity = velocity;
        }

        void RestoreJetSki()
        {
            W.JetSki.Rider = -1;
            W.JetSki.Velocity = Vector2.zero;
            W.JetSki.YawRate = W.JetSki.Steering = 0;
            _jetSkiInputUntil = 0;
            if (W.JetSki.State != JetSkiState.Unowned && !JetSki.Fits(L, W.Startup.DeckWings, W.JetSki.Position, W.JetSki.Yaw))
                OrderJetSki();
        }
    }
}
