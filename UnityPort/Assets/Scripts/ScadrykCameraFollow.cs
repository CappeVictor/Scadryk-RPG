using UnityEngine;

public sealed class ScadrykCameraFollow : MonoBehaviour
{
    [SerializeField, Min(0.1f)] private float smoothTime = 0.18f;
    private Transform target;
    private Vector3 followPosition;
    private Vector3 velocity;
    private float shakeUntil, shakeStrength;
    internal bool IsShaking => shakeStrength > 0f && Time.time < shakeUntil;
    public void SetTarget(Transform value)
    {
        target = value;
        velocity = Vector3.zero;
        shakeUntil = 0f;
        shakeStrength = 0f;
        if (target == null) return;
        followPosition = target.position;
        followPosition.z = -10f;
        transform.position = followPosition;
    }
    public void Shake(float strength, float duration)
    {
        if (ScadrykSettings.ReduceShake) return;
        shakeStrength = Mathf.Max(shakeStrength, strength);
        shakeUntil = Mathf.Max(shakeUntil, Time.time + duration);
    }
    internal void ApplyReducedMotion()
    {
        if (!ScadrykSettings.ReduceShake) return;
        shakeStrength = 0f;
        shakeUntil = 0f;
    }
    private void LateUpdate() => UpdateView(Time.time, Time.deltaTime);

    internal void UpdateView(float now, float deltaTime)
    {
        if (target == null) return;
        Vector3 goal = new Vector3(target.position.x, target.position.y, -10f);
        if (deltaTime > 0f)
            followPosition = Vector3.SmoothDamp(followPosition, goal, ref velocity, smoothTime, Mathf.Infinity, deltaTime);
        ApplyReducedMotion();
        Vector2 offset = Vector2.zero;
        if (now < shakeUntil)
        {
            float fade = Mathf.Clamp01((shakeUntil - now) / 0.25f);
            Vector2 impulse = new Vector2(Mathf.Sin(now * 67f), Mathf.Cos(now * 83f));
            offset = Vector2.ClampMagnitude(impulse, 1f) * shakeStrength * fade;
        }
        else shakeStrength = 0f;
        transform.position = followPosition + (Vector3)offset;
    }
}
