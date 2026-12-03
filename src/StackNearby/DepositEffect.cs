using UnityEngine;

namespace StackNearby
{
    /// <summary>
    /// An orange stream of particles flowing from the player to a chest that items were stacked into.
    /// The more items went into the chest, the thicker, denser and brighter the stream.
    /// </summary>
    internal class DepositEffect : MonoBehaviour
    {
        private const float EmitDuration = 0.7f;
        private const float TravelTime = 0.55f;
        private const float MinSpeed = 8f;
        /// <summary>Item count at which the stream reaches full thickness.</summary>
        private const int FullAmount = 200;

        private static readonly Color Orange = new Color(1f, 0.55f, 0.1f, 1f);
        private static Material _material;

        private ParticleSystem _ps;
        private Player _player;
        private Vector3 _target;
        private float _rate;
        private float _size;
        private float _spread;
        private float _emitAccum;
        private float _elapsed;
        private float _maxLifetime;

        internal static void Spawn(Player player, Container chest, int moved)
        {
            if (!Plugin.ShowDepositParticles.Value || player == null || chest == null || moved <= 0)
                return;
            Material mat = GetMaterial();
            if (mat == null)
                return;

            // 0 for a single item, 1 at FullAmount or more. Log scale so small deposits are still visible
            // and big ones clearly stand out.
            float t = Mathf.Clamp01(Mathf.Log(moved) / Mathf.Log(FullAmount));

            var go = new GameObject("StackNearby_DepositEffect");
            var fx = go.AddComponent<DepositEffect>();
            fx._player = player;
            fx._target = ChestCenter(chest);
            fx._rate = Mathf.Lerp(45f, 260f, t);
            fx._size = Mathf.Lerp(0.07f, 0.2f, t);
            fx._spread = Mathf.Lerp(0.02f, 0.22f, t);
            fx._ps = fx.CreateParticleSystem(mat, Mathf.Lerp(0.55f, 1f, t));
        }

        private ParticleSystem CreateParticleSystem(Material mat, float alpha)
        {
            var ps = gameObject.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = ps.main;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 2000;
            main.startColor = new Color(Orange.r, Orange.g, Orange.b, alpha);
            main.gravityModifier = 0f;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.enabled = false; // we emit manually

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = false;

            // Fade in quickly, fade out as the particle reaches the chest.
            ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
            col.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(new Color(1f, 0.8f, 0.35f), 0f), new GradientColorKey(Orange, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.12f), new GradientAlphaKey(1f, 0.8f), new GradientAlphaKey(0f, 1f) });
            col.color = gradient;

            ParticleSystem.SizeOverLifetimeModule sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 0.6f), new Keyframe(0.3f, 1f), new Keyframe(1f, 0.4f)));

            var renderer = GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.sharedMaterial = mat;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            ps.Play();
            return ps;
        }

        private void Update()
        {
            _elapsed += Time.deltaTime;

            if (_elapsed < EmitDuration && _player != null)
            {
                _emitAccum += _rate * Time.deltaTime;
                int count = (int)_emitAccum;
                _emitAccum -= count;
                Vector3 source = PlayerSource(_player);
                for (int i = 0; i < count; i++)
                    EmitOne(source);
            }
            else if (_elapsed >= EmitDuration + _maxLifetime + 0.1f || _ps == null || _ps.particleCount == 0)
            {
                Destroy(gameObject);
            }
        }

        private void EmitOne(Vector3 source)
        {
            // Offset both ends in the same direction so the stream is a tube of roughly constant width,
            // narrowing a bit at the chest end.
            Vector3 offset = Random.insideUnitSphere * _spread;
            Vector3 from = source + offset;
            Vector3 to = _target + offset * 0.35f;
            Vector3 delta = to - from;
            float dist = delta.magnitude;
            if (dist < 0.05f)
                return;

            float speed = Mathf.Max(dist / TravelTime, MinSpeed) * Random.Range(0.9f, 1.1f);
            float lifetime = dist / speed;
            _maxLifetime = Mathf.Max(_maxLifetime, lifetime);

            var p = new ParticleSystem.EmitParams
            {
                position = from,
                velocity = delta / dist * speed,
                startLifetime = lifetime,
                startSize = _size * Random.Range(0.7f, 1.3f),
                applyShapeToPosition = false,
            };
            _ps.Emit(p, 1);
        }

        private static Vector3 PlayerSource(Player player) => player.transform.position + Vector3.up * 1.1f;

        private static Vector3 ChestCenter(Container chest)
        {
            // Carts and ships are much bigger than their storage, so only use mesh bounds for chest pieces.
            if (chest.m_piece != null && chest.m_wagon == null)
            {
                bool found = false;
                var bounds = new Bounds();
                foreach (MeshRenderer r in chest.GetComponentsInChildren<MeshRenderer>())
                {
                    if (!r.enabled) continue;
                    if (found) bounds.Encapsulate(r.bounds);
                    else { bounds = r.bounds; found = true; }
                }
                if (found)
                    return bounds.center;
            }
            return chest.transform.position + Vector3.up * 0.4f;
        }

        private static Material GetMaterial()
        {
            if (_material != null)
                return _material;

            Shader shader = null;
            // Alpha-blended first so the stream stays orange on bright backgrounds (additive washes out to white).
            foreach (string name in new[] { "Sprites/Default", "UI/Default", "Legacy Shaders/Particles/Alpha Blended", "Legacy Shaders/Particles/Additive" })
            {
                shader = Shader.Find(name);
                if (shader != null)
                    break;
            }
            if (shader == null)
            {
                Plugin.LogWarning("No particle shader found; deposit particles disabled");
                return null;
            }

            _material = new Material(shader)
            {
                name = "StackNearby_DepositParticle",
                mainTexture = CreateGlowTexture(),
                renderQueue = 3100,
            };
            Plugin.Log($"Deposit particles use shader '{shader.name}'");
            return _material;
        }

        /// <summary>Soft round dot so particles aren't drawn as squares.</summary>
        private static Texture2D CreateGlowTexture()
        {
            const int size = 32;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                name = "StackNearby_Glow",
            };
            float half = (size - 1) / 2f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = Mathf.Sqrt((x - half) * (x - half) + (y - half) * (y - half)) / half;
                    float a = Mathf.Clamp01(1f - d);
                    a = a * a;
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply();
            return tex;
        }
    }
}
