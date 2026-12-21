using UnityEngine;
using UmbraReach.Player;

namespace UmbraReach.Quest
{
    /// <summary>
    /// Stage 1 quest collectible: 3 Power Cells placed across Garden Terraces, Canyon Floor, and Hydro Docks.
    /// Tall vertical light shaft + trigger column reaches the Y=16 flight plane.
    /// </summary>
    public class PowerCell : MonoBehaviour
    {
        [SerializeField] private string cellLabel = "Power Cell";
        [SerializeField] private float pickupRadius = 3.2f;
        [SerializeField] private Transform visualSpinRoot;

        public string CellLabel => cellLabel;
        public bool IsCollected { get; private set; }

        private Vector3 _baseLocalPos;

        private void Awake()
        {
            if (visualSpinRoot == null) visualSpinRoot = transform;
            _baseLocalPos = visualSpinRoot.localPosition;
        }

        public void Configure(string label, Transform spinRoot = null)
        {
            cellLabel = label;
            if (spinRoot != null)
            {
                visualSpinRoot = spinRoot;
                _baseLocalPos = visualSpinRoot.localPosition;
            }
        }

        private void Update()
        {
            if (IsCollected) return;

            if (visualSpinRoot != null)
            {
                visualSpinRoot.Rotate(Vector3.up, 55f * Time.deltaTime, Space.Self);
                visualSpinRoot.localPosition = _baseLocalPos + new Vector3(0f, Mathf.Sin(Time.time * 2.4f) * 0.25f, 0f);
            }

            ShuttleController shuttle = ShuttleController.Instance;
            if (shuttle == null) return;

            Vector3 a = shuttle.transform.position;
            Vector3 b = transform.position;
            float distSq = (a.x - b.x) * (a.x - b.x) + (a.z - b.z) * (a.z - b.z);
            if (distSq <= pickupRadius * pickupRadius)
            {
                Collect();
            }
        }

        private void Collect()
        {
            if (IsCollected) return;
            IsCollected = true;
            QuestManager.Instance?.RegisterPowerCellCollected(this);
            gameObject.SetActive(false);
        }
    }
}
