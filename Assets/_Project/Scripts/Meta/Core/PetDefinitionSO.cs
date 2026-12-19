using UnityEngine;

namespace SurvivorIO.Meta.Core
{
    public enum PetArchetype
    {
        Croaky = 0,
        Murica = 1,
        Rex = 2,
        Cheshire = 3
    }

    [CreateAssetMenu(fileName = "PetDefinition", menuName = "SurvivorIO/Meta/Pet Definition")]
    public class PetDefinitionSO : ScriptableObject
    {
        public string petId;
        public string displayName;
        public PetArchetype archetype;
        public Sprite icon;
        public Sprite worldSprite;
        public Sprite projectileSprite;
        public float baseAtk = 22f;
        public float atkPerLevel = 5f;
        public float baseHp = 60f;
        public float hpPerLevel = 14f;
        public float attackCooldown = 2.2f;
        public float skillDamageMultiplier = 1.4f;
        [TextArea] public string skillDescription;
    }
}
