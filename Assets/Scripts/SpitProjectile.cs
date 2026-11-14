using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
public class SpitProjectile : MonoBehaviour
{
    private const float MaxLifetime = 10f;

    private void Start()
    {
        // Trigger mode makes this a pure hit detector, so the spit never pushes the player or Gurt
        GetComponent<Collider>().isTrigger = true;

        // Failsafe: Destroy after 10 seconds if it flies off the map
        Destroy(gameObject, MaxLifetime);
    }

    // Called by the shooter right after Instantiate, before the first physics step. Ignoring the shooter's
    // colliders (rather than relying on layers/tags) guarantees the spit can never hit its owner, even though
    // it spawns inside or touching the owner's collider.
    public void Launch(Vector3 velocity, Collider[] ignoredColliders)
    {
        Collider[] own = GetComponentsInChildren<Collider>();
        if (ignoredColliders != null)
        {
            foreach (Collider ignored in ignoredColliders)
            {
                if (ignored == null) continue;
                foreach (Collider mine in own)
                {
                    Physics.IgnoreCollision(mine, ignored, true);
                }
            }
        }

        Rigidbody rb = GetComponent<Rigidbody>();
        rb.linearVelocity = velocity;
    }

    private void OnTriggerEnter(Collider other)
    {
        // Destroys the spit instantly upon touching any non-ignored collider (player, wall, floor)
        Destroy(gameObject);
    }
}