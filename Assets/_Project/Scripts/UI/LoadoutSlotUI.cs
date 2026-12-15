using SurvivorIO.Core;
using UnityEngine;
using UnityEngine.UI;

namespace SurvivorIO.UI
{
    /// <summary>
    /// Displays a single slot inside the 6+6 Active Weapon / Passive Supply HUD trays.
    /// </summary>
    public sealed class LoadoutSlotUI : MonoBehaviour
    {
        [SerializeField] private Image frameImage;
        [SerializeField] private Image iconImage;
        [SerializeField] private GameObject[] levelStars;
        [SerializeField] private GameObject evoBadge;
        [SerializeField] private Color emptyFrameColor = new Color(0.20f, 0.24f, 0.32f, 0.72f);
        [SerializeField] private Color normalFrameColor = new Color(0.86f, 0.93f, 1f, 1f);
        [SerializeField] private Color evoFrameColor = new Color(1f, 0.80f, 0.22f, 1f);

        private bool _hasPopulated;

        private void Awake()
        {
            if (!_hasPopulated)
            {
                SetEmpty();
            }
        }

        public void SetupReferences(Image frame, Image icon, GameObject[] stars, GameObject evoBadgeObject)
        {
            frameImage = frame;
            iconImage = icon;
            levelStars = stars;
            evoBadge = evoBadgeObject;
        }

        public void SetEmpty()
        {
            _hasPopulated = false;

            if (frameImage != null)
            {
                frameImage.color = emptyFrameColor;
            }

            if (iconImage != null)
            {
                iconImage.sprite = null;
                iconImage.enabled = false;
            }

            if (evoBadge != null)
            {
                evoBadge.SetActive(false);
            }

            if (levelStars != null)
            {
                for (int i = 0; i < levelStars.Length; i++)
                {
                    if (levelStars[i] != null)
                    {
                        levelStars[i].SetActive(false);
                    }
                }
            }
        }

        public void SetSlot(in OwnedSlotView view)
        {
            _hasPopulated = true;

            if (frameImage != null)
            {
                frameImage.color = view.isEvolved ? evoFrameColor : normalFrameColor;
            }

            if (iconImage != null)
            {
                iconImage.sprite = view.icon;
                iconImage.enabled = view.icon != null;
            }

            if (evoBadge != null)
            {
                evoBadge.SetActive(view.isEvolved);
            }

            if (levelStars != null)
            {
                int starCount = levelStars.Length;
                int activeStars = view.isEvolved
                    ? starCount
                    : Mathf.Clamp(view.level, 0, starCount);

                for (int i = 0; i < starCount; i++)
                {
                    if (levelStars[i] != null)
                    {
                        levelStars[i].SetActive(i < activeStars);
                    }
                }
            }
        }
    }
}
