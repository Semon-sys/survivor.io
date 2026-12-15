using UnityEngine;

namespace SurvivorIO.Meta.Inventory
{
    /// <summary>
    /// Convenience bootstrapper component for the future meta stat modules
    /// (Pets, Tech Parts, Collectibles). Attaching FutureSystemsStubs onto AppBootstrap
    /// automatically ensures PetManagerStub, TechPartManagerStub, and CollectibleManagerStub
    /// are attached (each in its own Unity-compliant MonoBehaviour file) and registered
    /// on MetaServices.Stats.
    /// </summary>
    public class FutureSystemsStubs : MonoBehaviour
    {
        public PetManagerStub PetStub { get; private set; }
        public TechPartManagerStub TechPartStub { get; private set; }
        public CollectibleManagerStub CollectibleStub { get; private set; }

        private void Awake()
        {
            EnsureStubComponents();
        }

        private void Start()
        {
            InitializeAll();
        }

        /// <summary>
        /// Ensures all three future-system MonoBehaviour stubs exist on this GameObject
        /// and registers them with MetaServices.Stats. Safe to call repeatedly from AppBootstrap.
        /// </summary>
        public void InitializeAll()
        {
            EnsureStubComponents();
            PetStub.Initialize();
            TechPartStub.Initialize();
            CollectibleStub.Initialize();
        }

        private void EnsureStubComponents()
        {
            if (PetStub == null)
            {
                PetStub = GetComponent<PetManagerStub>() ?? gameObject.AddComponent<PetManagerStub>();
            }

            if (TechPartStub == null)
            {
                TechPartStub = GetComponent<TechPartManagerStub>() ?? gameObject.AddComponent<TechPartManagerStub>();
            }

            if (CollectibleStub == null)
            {
                CollectibleStub = GetComponent<CollectibleManagerStub>() ?? gameObject.AddComponent<CollectibleManagerStub>();
            }
        }
    }
}
