using UnityEngine;

namespace UmbraReach.Plague
{
    /// <summary>
    /// Smoothly scrolls wave textures (supporting dual counter-drifting ocean layers) so the
    /// extended turquoise sea surrounding the 7-hex colony reads with subtle living water motion.
    /// </summary>
    [RequireComponent(typeof(Renderer))]
    public class OceanScroller : MonoBehaviour
    {
        [SerializeField] private Vector2 scrollSpeed = new Vector2(0.011f, 0.007f);
        [SerializeField] private Vector2 tiling = new Vector2(44f, 44f);
        [SerializeField] private float bobAmplitude = 0.04f;
        [SerializeField] private float bobSpeed = 0.55f;

        private Material _mat;
        private Vector2 _offset;
        private float _baseY;
        private static readonly int BaseMapSt = Shader.PropertyToID("_BaseMap_ST");

        public void Configure(Vector2 speed, Vector2 tile, float bobAmp = 0.04f)
        {
            scrollSpeed = speed;
            tiling = tile;
            bobAmplitude = bobAmp;
        }

        private void Start()
        {
            _baseY = transform.position.y;
            var r = GetComponent<Renderer>();
            if (r != null) _mat = r.material;
            if (_mat != null)
            {
                if (_mat.HasProperty("_BaseMap")) _mat.SetTextureScale("_BaseMap", tiling);
                _mat.mainTextureScale = tiling;
            }
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            if (_mat != null)
            {
                _offset += scrollSpeed * dt;
                _offset.x = Mathf.Repeat(_offset.x, 1f);
                _offset.y = Mathf.Repeat(_offset.y, 1f);
                if (_mat.HasProperty("_BaseMap")) _mat.SetTextureOffset("_BaseMap", _offset);
                else _mat.mainTextureOffset = _offset;
                if (_mat.HasProperty(BaseMapSt))
                    _mat.SetVector(BaseMapSt, new Vector4(tiling.x, tiling.y, _offset.x, _offset.y));
            }

            if (bobAmplitude > 0.0001f)
            {
                Vector3 p = transform.position;
                p.y = _baseY + Mathf.Sin(Time.unscaledTime * bobSpeed) * bobAmplitude;
                transform.position = p;
            }
        }

        private void OnDestroy()
        {
            if (_mat != null) Destroy(_mat);
        }
    }
}
