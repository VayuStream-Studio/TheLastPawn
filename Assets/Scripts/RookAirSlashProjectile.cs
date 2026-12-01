using UnityEngine;

public class RookAirSlashProjectile : MonoBehaviour
{
    [SerializeField] private float collisionRadius = 0.28f;

    private Transform target;
    private Transform owner;
    private float speed = 14f;
    private float lifetime = 2.5f;
    private int damage = 1;
    private float age;

    public void Initialize(Transform targetTransform, float projectileSpeed,
        int projectileDamage, float maxLifetime, Transform ownerTransform = null)
    {
        target = targetTransform;
        owner = ownerTransform;
        speed = Mathf.Max(0.1f, projectileSpeed);
        damage = Mathf.Max(1, projectileDamage);
        lifetime = Mathf.Max(0.1f, maxLifetime);
    }

    private void Update()
    {
        age += Time.deltaTime;
        if (age >= lifetime)
        {
            Destroy(gameObject);
            return;
        }

        Vector3 direction = transform.forward;
        float step = speed * Time.deltaTime;
        if (direction.sqrMagnitude < 0.001f)
        {
            Destroy(gameObject);
            return;
        }

        RaycastHit[] hits = Physics.SphereCastAll(
            transform.position, collisionRadius, direction, step,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);

        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
        for (int i = 0; i < hits.Length; i++)
        {
            Collider hitCollider = hits[i].collider;
            if (hitCollider == null)
                continue;

            Transform hitTransform = hitCollider.transform;
            if (hitTransform == transform || hitTransform.IsChildOf(transform))
                continue;
            if (owner != null && (hitTransform == owner || hitTransform.IsChildOf(owner)))
                continue;

            PlayerHealth health = hitCollider.GetComponentInParent<PlayerHealth>();
            if (health != null)
            {
                health.TakeDamage(damage);
                LastPawnAudioDirector.PlaySfx("PlayerHit", health.transform.position, 0.75f);
            }

            Destroy(gameObject);
            return;
        }

        transform.position += direction.normalized * step;
    }
}
