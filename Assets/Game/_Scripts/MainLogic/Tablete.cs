using UnityEngine;

public class Tablete : MonoBehaviour
{
    [Header("Положения")]
    [SerializeField] private Transform loweredPoint;
    [SerializeField] private Transform raisedPoint;
    [SerializeField] private bool startRaised;

    [Header("Движение")]
    [Min(0.01f)]
    [SerializeField] private float moveDuration = 0.3f;

    [Header("Дрожание рук")]
    [SerializeField] private Vector2 shakeAmplitude = new Vector2(0.015f, 0.025f);

    [Min(0f)]
    [SerializeField] private float shakeFrequency = 1.8f;

    private bool isRaised;
    private float progress;
    private float shakeTime;

    private void Awake()
    {
        if (loweredPoint == null || raisedPoint == null)
        {
            Debug.LogError("Tablete: назначь обе точки в Inspector.", this);
            enabled = false;
            return;
        }

        isRaised = startRaised;
        progress = isRaised ? 1f : 0f;
        ApplyPosition();
    }

    private void Update()
    {
        float dt = Time.deltaTime;
        float target = isRaised ? 1f : 0f;

        progress = Mathf.MoveTowards(
            progress,
            target,
            dt / Mathf.Max(0.01f, moveDuration)
        );

        shakeTime += dt;
        ApplyPosition();
    }

    public void Raise()
    {
        isRaised = true;
    }

    public void Lower()
    {
        isRaised = false;
    }

    private void ApplyPosition()
    {
        float blend = Mathf.SmoothStep(0f, 1f, progress);
        Vector3 position = Vector3.Lerp(
            loweredPoint.position,
            raisedPoint.position,
            blend
        );

        float phase = shakeTime * shakeFrequency * 2f * Mathf.PI;
        Vector3 shake = new Vector3(
            Mathf.Sin(phase * 0.73f) * shakeAmplitude.x,
            Mathf.Sin(phase) * shakeAmplitude.y,
            0f
        ) * blend;

        // Дрожание по осям родителя, а не обязательно по мировым X и Y.
        if (transform.parent != null)
            shake = transform.parent.TransformVector(shake);

        transform.position = position + shake;
    }
}