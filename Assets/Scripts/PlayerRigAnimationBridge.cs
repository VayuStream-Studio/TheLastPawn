using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Drives the Starter Assets humanoid Animator from the existing first-person
/// PlayerCapsule CharacterController. The visual rig has no second controller
/// and no root motion, so the established gameplay collision/movement stays authoritative.
/// </summary>
[DisallowMultipleComponent]
public sealed class PlayerRigAnimationBridge : MonoBehaviour
{
    public Transform playerRoot;
    public CharacterController characterController;
    public Animator animator;
    [Min(0.1f)] public float fullRunSpeed = 5.6f;
    [Range(0.01f, 0.5f)] public float animationDampTime = 0.12f;

    private readonly HashSet<string> parameters = new HashSet<string>();
    private bool wasGrounded;

    private void Awake()
    {
        if (playerRoot == null)
            playerRoot = transform.parent;
        if (characterController == null && playerRoot != null)
            characterController = playerRoot.GetComponent<CharacterController>();
        if (animator == null)
            animator = GetComponentInChildren<Animator>(true);

        if (animator != null)
        {
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            AnimatorControllerParameter[] values = animator.parameters;
            for (int i = 0; i < values.Length; i++)
                parameters.Add(values[i].name);
        }

        wasGrounded = characterController != null && characterController.isGrounded;
    }

    private void Update()
    {
        if (animator == null || characterController == null)
            return;

        Vector3 velocity = characterController.velocity;
        float planarSpeed = new Vector3(velocity.x, 0f, velocity.z).magnitude;
        float normalizedSpeed = Mathf.Clamp01(planarSpeed / Mathf.Max(0.1f, fullRunSpeed));
        // StarterAssetsThirdPerson's blend tree uses 0 / 2 / 6 thresholds,
        // rather than a normalized 0..1 value. Feed that expected range.
        float blendTreeSpeed = normalizedSpeed * 6f;
        bool grounded = characterController.isGrounded;
        bool rising = !grounded && velocity.y > 0.12f;
        bool falling = !grounded && velocity.y < -0.12f;

        if (Has("Speed"))
            animator.SetFloat("Speed", blendTreeSpeed, animationDampTime, Time.deltaTime);
        if (Has("MotionSpeed"))
            animator.SetFloat("MotionSpeed", normalizedSpeed > 0.04f ? 1f : 0f, animationDampTime, Time.deltaTime);
        if (Has("Grounded"))
            animator.SetBool("Grounded", grounded);
        if (Has("Jump"))
            animator.SetBool("Jump", rising && wasGrounded);
        if (Has("FreeFall"))
            animator.SetBool("FreeFall", falling);

        wasGrounded = grounded;
    }

    private bool Has(string parameterName)
    {
        return parameters.Contains(parameterName);
    }
}
