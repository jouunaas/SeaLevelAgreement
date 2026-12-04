using UnityEngine;

namespace SLA.Water
{
    [DisallowMultipleComponent]
    public sealed class WaterLens : MonoBehaviour
    {
        const float DropLifetime = 2.4f;
        const float WetThreshold = .045f;
        const float DryThreshold = .025f;

        bool _submerged;
        float _wetTime;
        float _splashAt = float.NegativeInfinity;
        float _splashSeed;
        public float Immersion { get; private set; }
        public float DropAge => Mathf.Clamp(Time.unscaledTime - _splashAt, 0, DropLifetime);
        public bool Active => Immersion > .002f || DropAge < DropLifetime;
        public Vector4 Parameters => new(Immersion, DropAge / DropLifetime, _splashSeed, Time.unscaledTime);

        void LateUpdate()
        {
            var ocean = Ocean.Instance;
            if (!ocean) { Clear(); return; }
            var eye = transform.position;
            float depth = ocean.SurfaceAt(eye) - eye.y;
            float dt = Time.unscaledDeltaTime;

            if (!_submerged && depth > WetThreshold)
            {
                _submerged = true;
                _wetTime = 0;
                _splashAt = float.NegativeInfinity;
            }
            if (_submerged)
            {
                _wetTime += dt;
                if (depth < -DryThreshold)
                {
                    if (_wetTime > .075f)
                    {
                        _splashAt = Time.unscaledTime;
                        _splashSeed = Mathf.Repeat(_splashSeed + 3.17f, 19.7f);
                    }
                    _submerged = false;
                }
            }
            float target = _submerged ? Mathf.Lerp(.45f, 1, Mathf.InverseLerp(.035f, .55f, depth)) : 0;
            Immersion = Mathf.MoveTowards(Immersion, target, dt * (_submerged ? 5.5f : 4.5f));
        }

        public void Clear()
        {
            _submerged = false;
            _wetTime = 0;
            _splashAt = float.NegativeInfinity;
            Immersion = 0;
        }
    }
}
