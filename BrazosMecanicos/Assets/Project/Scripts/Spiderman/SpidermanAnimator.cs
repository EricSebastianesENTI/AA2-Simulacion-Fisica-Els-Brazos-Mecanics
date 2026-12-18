using UnityEngine;
#region Information
// Part visual: connecta la maquina d'estats de SpidermanMovement amb l'Animator del model.
//
//   Quiet       -> Idle (bucle)
//   Corrent     -> Run (bucle, velocitat segons la velocitat horitzontal)
//   Saltant     -> Jump, comenca despres d'ajupir-se (ja som a l'aire) i es congela a la pose de caiguda
//   Caient      -> Jump congelat a la pose de caiguda
//   Balancejant -> ThrowWeb, es congela amb el brac estirat aguantant la teranyina
//
// Els estats de l'Animator no tenen transicions: es canvia amb CrossFade des d'aqui.
// Cada estat fa servir el parametre "Speed" com a multiplicador, aixi es pot congelar un clip
// sense aturar el fos (crossfade) entre estats.
#endregion
[DefaultExecutionOrder(100)]   // despres de SpidermanMovement, per llegir l'estat ja actualitzat
[RequireComponent(typeof(SpidermanMovement))]
public class SpidermanAnimator : MonoBehaviour
{
    public Animator animator;

    [Header("Fosos (s)")]
    public float crossFade = 0.15f;
    public float landFade = 0.12f;

    [Header("Punts dins dels clips (temps normalitzat)")]
    [Range(0, 1)] public float jumpStartAt = 0.22f;   // salta el tram d'ajupir-se
    [Range(0, 1)] public float fallPoseAt = 0.62f;    // pose de caiguda del clip Jump
    [Range(0, 1)] public float webStartAt = 0.10f;
    [Range(0, 1)] public float webHoldAt = 0.55f;     // brac estirat aguantant la teranyina

    [Header("Correr")]
    public float minRunAnimSpeed = 0.4f;
    public float maxRunAnimSpeed = 1.3f;

    static readonly int IdleState = Animator.StringToHash("Idle");
    static readonly int RunState = Animator.StringToHash("Run");
    static readonly int JumpState = Animator.StringToHash("Jump");
    static readonly int WebState = Animator.StringToHash("ThrowWeb");
    static readonly int SpeedParam = Animator.StringToHash("Speed");

    private SpidermanMovement movement;
    private SpidermanMovement.Moviment lastState;
    private bool started;

    void Awake()
    {
        movement = GetComponent<SpidermanMovement>();
        if (animator == null) animator = GetComponentInChildren<Animator>();
        animator.applyRootMotion = false;   // la posicio la porta SpidermanMovement
    }

    void Update()
    {
        if (animator == null || animator.runtimeAnimatorController == null) return;

        SpidermanMovement.Moviment state = movement.State;
        if (!started || state != lastState)
        {
            OnEnterState(state, started ? lastState : state);
            lastState = state;
            started = true;
        }
        UpdateState(state);
    }

    void OnEnterState(SpidermanMovement.Moviment state, SpidermanMovement.Moviment previous)
    {
        animator.SetFloat(SpeedParam, 1.0f);
        switch (state)
        {
            case SpidermanMovement.Moviment.Quiet:
                bool landing = previous == SpidermanMovement.Moviment.Saltant || previous == SpidermanMovement.Moviment.Caient;
                animator.CrossFadeInFixedTime(IdleState, landing ? landFade : crossFade);
                break;
            case SpidermanMovement.Moviment.Corrent:
                animator.CrossFadeInFixedTime(RunState, crossFade);
                break;
            case SpidermanMovement.Moviment.Saltant:
                animator.CrossFadeInFixedTime(JumpState, crossFade * 0.5f, 0, jumpStartAt * ClipLength("Jump"));
                break;
            case SpidermanMovement.Moviment.Caient:
                // Si ja estem al clip Jump (sortim d'un salt), el deixem arribar a la pose de caiguda
                if (!IsIn(JumpState))
                    animator.CrossFadeInFixedTime(JumpState, crossFade * 1.5f, 0, fallPoseAt * ClipLength("Jump"));
                break;
            case SpidermanMovement.Moviment.Balancejant:
                animator.CrossFadeInFixedTime(WebState, crossFade * 0.5f, 0, webStartAt * ClipLength("ThrowWeb"));
                break;
        }
    }

    void UpdateState(SpidermanMovement.Moviment state)
    {
        switch (state)
        {
            case SpidermanMovement.Moviment.Corrent:
            {
                MyVector3 v = movement.Velocity;
                float flat = MyMath.Sqrt(v.x * v.x + v.z * v.z);
                float k = movement.runSpeed > 0.0f ? flat / movement.runSpeed : 1.0f;
                animator.SetFloat(SpeedParam, MyMath.Clamp(k, minRunAnimSpeed, maxRunAnimSpeed));
                break;
            }
            case SpidermanMovement.Moviment.Saltant:
            case SpidermanMovement.Moviment.Caient:
                HoldAt(JumpState, fallPoseAt);
                break;
            case SpidermanMovement.Moviment.Balancejant:
                HoldAt(WebState, webHoldAt);
                break;
        }
    }

    // Congela l'estat quan arriba a "t" (temps normalitzat), sense tocar el fos en curs.
    void HoldAt(int stateHash, float t)
    {
        AnimatorStateInfo info = animator.IsInTransition(0) ? animator.GetNextAnimatorStateInfo(0)
                                                            : animator.GetCurrentAnimatorStateInfo(0);
        if (info.shortNameHash != stateHash) return;
        animator.SetFloat(SpeedParam, info.normalizedTime >= t ? 0.0f : 1.0f);
    }

    bool IsIn(int stateHash)
    {
        AnimatorStateInfo info = animator.IsInTransition(0) ? animator.GetNextAnimatorStateInfo(0)
                                                            : animator.GetCurrentAnimatorStateInfo(0);
        return info.shortNameHash == stateHash;
    }

    float ClipLength(string clipName)
    {
        foreach (AnimationClip c in animator.runtimeAnimatorController.animationClips)
            if (c.name == clipName) return c.length;
        return 1.0f;
    }
}
