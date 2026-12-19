using SurvivorIO.Core;
using UnityEngine;

namespace SurvivorIO.Meta.Core
{
    [CreateAssetMenu(fileName = "TechPartDefinition", menuName = "SurvivorIO/Meta/Tech Part Definition")]
    public class TechPartDefinitionSO : ScriptableObject
    {
        public string partId;
        public string displayName;
        public bool isAttackSlot = true;
        public WeaponId targetWeapon;
        public string modifierKey;
        public Sprite icon;
        public float baseStat = 24f;
        public float statPerLevel = 5f;
        public float baseEffectMagnitude = 0.20f;
        [TextArea] public string resonanceDescription;
    }
}
