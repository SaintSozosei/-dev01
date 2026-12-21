using UnityEngine;

namespace UmbraReach.Plague
{
    public enum BubbleType { Bio, Spread, Disrupt }

    /// <summary>
    /// A floating 3D bubble (GDD §3.5): orange Bio (+Bio-Points), violet Spread (burst of Bloom in its sector),
    /// blue Disrupt (knocks Purge back). Popped by a mouse click or by the Command Reticle (Space/E), with a
    /// swell-and-burst animation, shards and the pop SFX. Fades out after its lifetime.
    /// </summary>
    [RequireComponent(typeof(SphereCollider))]
    public class PoppableBubble : MonoBehaviour, IClickable
    {
        public BubbleType Type { get; private set; }
        public SectorNode Sector { get; private set; }
        public bool IsVolatile { get; private set; }

        private float _life;
        private float _age;
        private float _diameter;
        private float _phase;
        private Vector3 _basePos;
        private bool _popped;
        private float _popT;
        private Transform[] _shards;
        private Vector3[] _shardDirs;
        private BubbleSpawner _owner;
        private BeaconRing _halo;

        public bool IsClickable => !_popped;
        public string HoverLabel => (IsVolatile ? "VOLATILE " : "") + (Type == BubbleType.Bio ? "Bio-Point bubble (2x)" : Type == BubbleType.Spread ? "Spread Burst bubble" : "Purge Disrupt bubble");

        public void Init(BubbleSpawner owner, BubbleType type, SectorNode sector, float lifetime, float diameter, bool isVolatile = false)
        {
            _owner = owner;
            Type = type;
            Sector = sector;
            IsVolatile = isVolatile;
            _life = isVolatile ? lifetime * 0.62f : lifetime;
            _diameter = isVolatile ? diameter * 1.18f : diameter;
            _phase = Random.value * 6.28f;
            _basePos = transform.position;
            transform.localScale = Vector3.zero;
            // Glow halo + light so bubbles read as clickable at the full-board zoom level.
            Color glow = isVolatile
                ? (type == BubbleType.Spread ? new Color(1f, 0.35f, 0.92f) : new Color(1f, 0.82f, 0.2f))
                : (type == BubbleType.Bio ? new Color(1f, 0.6f, 0.2f) : type == BubbleType.Spread ? new Color(0.7f, 0.45f, 1f) : new Color(0.3f, 0.75f, 1f));
            var halo = new GameObject("Halo");
            halo.transform.SetParent(transform.parent, false);
            halo.transform.position = transform.position;
            _halo = halo.AddComponent<BeaconRing>();
            _halo.Configure(owner != null ? owner.RingMaterial : null, glow, _diameter * (isVolatile ? 0.9f : 0.75f), isVolatile ? 0.48f : 0.3f, isVolatile ? 2.1f : 1.7f, isVolatile ? 1.8f : 1.1f, isVolatile ? 2 : 1);
            var lightGo = new GameObject("Glow");
            lightGo.transform.SetParent(halo.transform, false);
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Point; light.color = glow; light.range = _diameter * 3.2f; light.intensity = isVolatile ? 4.8f : 3f;
            light.shadows = LightShadows.None;

            var col = GetComponent<SphereCollider>();
            col.isTrigger = true;
            col.radius = 0.78f; // generous click radius (in local units of a unit sphere scaled to diameter)
        }

        public void OnPrimaryAction()
        {
            PopInternal(allowChain: true);
        }

        private void PopInternal(bool allowChain)
        {
            if (_popped) return;
            _popped = true;
            _popT = 0f;
            GetComponent<Collider>().enabled = false;
            if (_halo != null) { Destroy(_halo.gameObject); _halo = null; }
            int comboBonus = PlagueFeedbackFX.RegisterBubblePop(transform.position);
            ApplyEffect(comboBonus);
            SpawnShards();
            PlagueSession.BubblesPopped++;

            // Neural Override Apex: popping a bubble chain-pops nearby bubbles!
            var evo = EvolutionTreeManager.Instance;
            if (allowChain && evo != null && evo.NeuralOverride)
            {
                int chained = 0;
                foreach (PoppableBubble other in FindObjectsByType<PoppableBubble>())
                {
                    if (other == this || !other.IsClickable) continue;
                    if (Vector3.Distance(transform.position, other.transform.position) <= 72f)
                    {
                        other.PopInternal(allowChain: false);
                        chained++;
                        if (chained >= 2) break;
                    }
                }
            }
        }

        private void ApplyEffect(int comboBonusBp)
        {
            var om = OutbreakManager.Instance;
            var evo = EvolutionTreeManager.Instance;
            if (om == null) return;
            if (comboBonusBp > 0) om.AddBioPoints(comboBonusBp);
            switch (Type)
            {
                case BubbleType.Bio:
                    int bp = (evo != null ? evo.BioBubbleValue : 2) * (IsVolatile ? 2 : 1);
                    // H5 Cold/Wet Docks spawn richer BP bubbles; high Alert (>= 50%) grants +1 bonus BP
                    if (Sector != null && Sector.biome == HexBiome.ColdWet) bp += 1;
                    if (om.Alert >= 50f) bp += 1;
                    om.AddBioPoints(bp);
                    PlagueFeedbackFX.SpawnFloatingText(transform.position, $"+{bp} BP", IsVolatile ? new Color(1f, 0.88f, 0.28f) : new Color(1f, 0.65f, 0.25f), IsVolatile ? 20 : 18);
                    break;
                case BubbleType.Spread:
                    float amount = (evo != null ? evo.SpreadBubbleValue : 8f) * (IsVolatile ? 1.5f : 1f);
                    om.BoostSector(Sector, amount);
                    PlagueFeedbackFX.SpawnFloatingText(transform.position, $"+{PlagueCulture.Pct(amount)} BLOOM", new Color(0.82f, 0.45f, 1f), IsVolatile ? 20 : 18);
                    PlagueNews.Post($"Spore burst over {(Sector != null ? Sector.sectorName : "the canyon")} (+{PlagueCulture.Pct(amount)} Bloom)", NewsTone.Bloom);
                    break;
                case BubbleType.Disrupt:
                    float knock = (evo != null ? evo.DisruptBubbleValue : 3f) * (IsVolatile ? 1.5f : 1f);
                    om.AddPurge(-knock);
                    PlagueFeedbackFX.SpawnFloatingText(transform.position, $"-{PlagueCulture.Pct(knock)} PURGE", new Color(0.27f, 0.9f, 1f), 18);
                    PlagueNews.Post($"Purge lab data corrupted — research set back {PlagueCulture.Pct(knock)}", NewsTone.Good);
                    break;
            }
        }

        private void SpawnShards()
        {
            var r = GetComponent<Renderer>();
            Material mat = r != null ? r.sharedMaterial : null;
            _shards = new Transform[8];
            _shardDirs = new Vector3[8];
            for (int i = 0; i < _shards.Length; i++)
            {
                var s = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Destroy(s.GetComponent<Collider>());
                s.transform.SetParent(transform.parent, false);
                s.transform.position = transform.position;
                s.transform.localScale = Vector3.one * _diameter * 0.18f;
                if (mat != null) s.GetComponent<Renderer>().sharedMaterial = mat;
                float ang = i * Mathf.PI * 2f / _shards.Length;
                _shardDirs[i] = new Vector3(Mathf.Cos(ang), Random.Range(0.2f, 0.9f), Mathf.Sin(ang));
                _shards[i] = s.transform;
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (_popped)
            {
                // Crisp pop: swell 0.12 s, then shards fly out and shrink.
                _popT += Time.unscaledDeltaTime;
                float k = Mathf.Clamp01(_popT / 0.12f);
                transform.localScale = Vector3.one * _diameter * (1f + 0.6f * k) * (1f - k);
                if (_shards != null)
                {
                    float sk = Mathf.Clamp01(_popT / 0.45f);
                    for (int i = 0; i < _shards.Length; i++)
                    {
                        if (_shards[i] == null) continue;
                        _shards[i].position = transform.position + _shardDirs[i] * (_diameter * 2.2f * sk);
                        _shards[i].localScale = Vector3.one * _diameter * 0.18f * (1f - sk);
                    }
                }
                if (_popT >= 0.45f) Despawn();
                return;
            }

            _age += dt;
            float grow = Mathf.Clamp01(_age / 0.35f);
            float remaining = _life - _age;
            float fade = Mathf.Clamp01(remaining / 0.6f);
            float pulseSpeed = remaining < 2f ? 14f : 4f;   // pulses faster in its last 2 seconds
            float pulse = 1f + 0.08f * Mathf.Sin(Time.time * pulseSpeed + _phase);
            transform.localScale = Vector3.one * _diameter * grow * fade * pulse;
            transform.position = _basePos + Vector3.up * (1.2f * Mathf.Sin(Time.time * 1.9f + _phase));
            if (_halo != null) _halo.transform.position = transform.position;

            if (_age >= _life) Despawn();
        }

        private void Despawn()
        {
            if (_halo != null) { Destroy(_halo.gameObject); _halo = null; }
            if (_shards != null)
                foreach (Transform s in _shards) if (s != null) Destroy(s.gameObject);
            _owner?.NotifyGone(this);
            Destroy(gameObject);
        }
    }
}
