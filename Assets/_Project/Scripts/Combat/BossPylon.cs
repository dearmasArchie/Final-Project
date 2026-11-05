using System;
using UnityEngine;

namespace SignalLost
{
    /// <summary>
    /// Titan Phase 2 power pylon on the pier. Shootable (100 HP). When destroyed it goes dark, bursts into sparks and keeps crackling;
    /// Reboot() brings it back at a fraction of its health.
    /// </summary>
    [RequireComponent(typeof(Health))]
    public class BossPylon : MonoBehaviour
    {
        [SerializeField] Renderer[] glowRenderers;
        [SerializeField] Transform tetherPoint;

        Health health;
        AudioSource hum;
        Collider[] colliders;
        MaterialPropertyBlock dark;
        ParticleSystem crackle;

        public event Action<BossPylon> Destroyed;
        public bool IsDown => health.IsDead;
        public Transform TetherPoint => tetherPoint;

        void Awake()
        {
            health = GetComponent<Health>();
            hum = Sfx.Loop(gameObject, "hum", volumeScale: 0.6f, pitch: 1.4f);
            colliders = GetComponentsInChildren<Collider>();
            dark = new MaterialPropertyBlock();
            dark.SetColor("_BaseColor", new Color(0.1f, 0.1f, 0.1f));
            dark.SetColor("_EmissionColor", Color.black);
        }

        void OnEnable() => health.Died += OnDied;
        void OnDisable()
        {
            health.Died -= OnDied;
            StopCrackle();
        }

        Vector3 SparkPoint => tetherPoint != null ? tetherPoint.position : transform.position + Vector3.up * 3f;

        void StopCrackle()
        {
            if (crackle == null) return;
            Destroy(crackle.gameObject);
            crackle = null;
        }

        void OnDied()
        {
            foreach (var c in colliders) c.enabled = false;
            foreach (var r in glowRenderers) r.SetPropertyBlock(dark);
            if (hum != null) hum.Stop();
            ImpactFx.Explosion(SparkPoint, 0.7f);
            ImpactFx.Sparks(SparkPoint, continuous: false);               // a big burst of sparks as it dies
            crackle = ImpactFx.Sparks(SparkPoint, continuous: true, parent: transform);   // and it keeps sparking while it is down
            Destroyed?.Invoke(this);
        }

        public void Reboot(float healthFraction)
        {
            StopCrackle();
            health.SetHealth(health.Max * healthFraction);
            if (hum != null) hum.Play();
            foreach (var c in colliders) c.enabled = true;
            foreach (var r in glowRenderers) r.SetPropertyBlock(null);
        }
    }
}
