using SurvivorIO.Meta.Core;
using UnityEngine;

namespace SurvivorIO.Meta.Inventory
{
    /// <summary>
    /// Convenience bootstrapper component for companion Pets, Tech Parts, and Collectibles.
    /// Attaching FutureSystemsStubs onto AppBootstrap ensures live PetManager, live TechPartManager,
    /// and CollectibleManagerStub are attached and initialized (without registering duplicate
    /// legacy PetManagerStub / TechPartManagerStub stat providers).
    /// </summary>
    public class FutureSystemsStubs : MonoBehaviour
    {
        public PetManager Pets { get; private set; }
        public TechPartManager TechParts { get; private set; }
        public CollectibleManagerStub CollectibleStub { get; private set; }

        private void Awake()
        {
            EnsureComponents();
        }

        private void Start()
        {
            InitializeAll();
        }

        /// <summary>
        /// Ensures live PetManager, live TechPartManager, and CollectibleManagerStub exist on this
        /// GameObject, disables/unregisters any legacy Pet/TechPart stubs on this GameObject to
        /// prevent duplicate IStatProvider registrations, and initializes all three modules.
        /// Safe to call repeatedly from AppBootstrap.
        /// </summary>
        public void InitializeAll()
        {
            DisableLegacyDuplicateStubs();
            EnsureComponents();

            Pets.Initialize();
            TechParts.Initialize();
            CollectibleStub.Initialize();
        }

        private void EnsureComponents()
        {
            if (Pets == null)
            {
                Pets = GetComponent<PetManager>() ?? gameObject.AddComponent<PetManager>();
            }

            if (TechParts == null)
            {
                TechParts = GetComponent<TechPartManager>() ?? gameObject.AddComponent<TechPartManager>();
            }

            if (CollectibleStub == null)
            {
                CollectibleStub = GetComponent<CollectibleManagerStub>() ?? gameObject.AddComponent<CollectibleManagerStub>();
            }
        }

        private void DisableLegacyDuplicateStubs()
        {
            PetManagerStub legacyPetStub = GetComponent<PetManagerStub>();
            if (legacyPetStub != null)
            {
                MetaServices.Stats?.UnregisterProvider(legacyPetStub);
                legacyPetStub.enabled = false;
                if (Application.isPlaying)
                {
                    Destroy(legacyPetStub);
                }
            }

            TechPartManagerStub legacyTechStub = GetComponent<TechPartManagerStub>();
            if (legacyTechStub != null)
            {
                MetaServices.Stats?.UnregisterProvider(legacyTechStub);
                legacyTechStub.enabled = false;
                if (Application.isPlaying)
                {
                    Destroy(legacyTechStub);
                }
            }
        }
    }
}
