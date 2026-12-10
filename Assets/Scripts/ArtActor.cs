using UnityEngine;

namespace YifuArt
{
    [RequireComponent(typeof(SpriteRenderer))]
    public sealed class ArtActor : MonoBehaviour
    {
        public string actorId = "hero_daotong";
        public bool walking = true;
        public float playbackSpeed = 1;
        private SpriteRenderer view;
        private Animator animator;
        private ActorRow row;
        private Sprite[] frames;
        private Texture2D boundTexture;
        private Vector3 baseScale = Vector3.one;
        private float scaleMultiplier = 1f;
        private float impactPunch;
        private Color baseTint = Color.white;
        private Color hitFlashColor = Color.white;
        private float hitFlashRemain;
        private bool hasCustomTint;
        private SpriteRenderer shadowView;
        private bool singleFrameBob;
        private float clock;
        private bool ready;
        private void Start() { EnsureReady(); }
        private void EnsureReady()
        {
            if (ready) return;
            row = ArtCatalog.Actor(actorId);
            view = GetComponent<SpriteRenderer>();
            animator = GetComponent<Animator>();
            LoadFramesFromRow();
            ready = true;
        }
        private void LoadFramesFromRow()
        {
            frames = new Sprite[row.frames.Length];
            for (int i = 0; i < frames.Length; i++) frames[i] = ArtCatalog.Sprite(row.frames[i]);
            ArtCatalog.ApplySprite(view, frames[0]);
            boundTexture = frames[0] != null ? frames[0].texture : null;
            float height = row.staticVisibleHeightPx / 128f;
            baseScale = Vector3.one * row.displayHeight / Mathf.Max(height, .01f);
            transform.localScale = baseScale * scaleMultiplier;
            singleFrameBob = frames.Length <= 1 || (frames.Length > 1 && frames[0] == frames[1]);
        }
        public void ResetForPool(string newActorId, Vector2 pos, float customScaleMult = 1f)
        {
            actorId = newActorId;
            scaleMultiplier = customScaleMult > 0.01f ? customScaleMult : 1f;
            walking = false;
            playbackSpeed = 1f;
            clock = 0f;
            impactPunch = 0f;
            hitFlashRemain = 0f;
            hasCustomTint = false;
            baseTint = Color.white;
            transform.position = pos;
            transform.localRotation = Quaternion.identity;
            if (ready)
            {
                row = ArtCatalog.Actor(actorId);
                LoadFramesFromRow();
            }
            else
            {
                EnsureReady();
            }
            if (view != null) view.color = Color.white;
        }
        public void SetScaleMultiplier(float mult)
        {
            scaleMultiplier = mult > 0.01f ? mult : 1f;
        }
        public void SetTint(Color tint)
        {
            baseTint = tint;
            hasCustomTint = true;
            if (view != null && hitFlashRemain <= 0f) view.color = tint;
        }
        public void AttachShadow(SpriteRenderer shadow)
        {
            shadowView = shadow;
        }
        public SpriteRenderer GetShadow() => shadowView;
        public void TriggerHitFlash(Color flashColor, float duration = 0.09f, float punchScale = 0.14f)
        {
            hitFlashColor = flashColor;
            hitFlashRemain = Mathf.Max(hitFlashRemain, duration);
            impactPunch = Mathf.Max(impactPunch, punchScale);
        }
        private void LateUpdate()
        {
            if (view != null && view.sprite != null && view.sprite.texture != boundTexture)
            {
                boundTexture = view.sprite.texture;
                view.sharedMaterial = ArtCatalog.SpriteMaterialFor(boundTexture);
            }
        }
        public void Move(Vector2 delta)
        {
            EnsureReady();
            walking = delta.sqrMagnitude > .0001f;
            if (Mathf.Abs(delta.x) > .001f) view.flipX = delta.x < 0;
            transform.position += (Vector3)delta;
        }
        private void Update()
        {
            EnsureReady();
            view.sortingOrder = -Mathf.RoundToInt(transform.position.y * 100);
            if (hitFlashRemain > 0f)
            {
                hitFlashRemain -= Time.unscaledDeltaTime;
                view.color = hitFlashColor;
            }
            else if (hasCustomTint)
            {
                view.color = baseTint;
            }
            if (impactPunch > 0.001f)
            {
                impactPunch *= Mathf.Exp(-24f * Time.unscaledDeltaTime);
            }
            else
            {
                impactPunch = 0f;
            }
            Vector3 effectiveBase = baseScale * scaleMultiplier;
            float punchX = 1f + impactPunch * 0.9f;
            float punchY = 1f - impactPunch * 0.65f;
            if (animator != null && animator.runtimeAnimatorController != null)
            {
                animator.SetBool("Walking", walking);
                animator.speed = playbackSpeed;
                if (impactPunch > 0f) transform.localScale = new Vector3(effectiveBase.x * punchX, effectiveBase.y * punchY, effectiveBase.z);
                return;
            }
            if (!walking)
            {
                clock = 0;
                view.sprite = frames[0];
                if (singleFrameBob || impactPunch > 0f)
                {
                    transform.localScale = new Vector3(effectiveBase.x * punchX, effectiveBase.y * punchY, effectiveBase.z);
                    transform.localRotation = Quaternion.identity;
                }
                return;
            }
            if (singleFrameBob)
            {
                clock += Time.deltaTime * playbackSpeed * 9f;
                float bob = Mathf.Sin(clock);
                transform.localScale = new Vector3(effectiveBase.x * (1f - bob * 0.03f) * punchX, effectiveBase.y * (1f + bob * 0.04f) * punchY, effectiveBase.z);
                transform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Cos(clock * 0.5f) * 3.2f);
                view.sprite = frames[0];
                return;
            }
            transform.localScale = new Vector3(effectiveBase.x * punchX, effectiveBase.y * punchY, effectiveBase.z);
            float duration = 0;
            foreach (float seconds in row.seconds) duration += seconds;
            clock = (clock + Time.deltaTime * playbackSpeed) % duration;
            float cursor = clock;
            for (int i = 0; i < frames.Length; i++)
            {
                cursor -= row.seconds[i];
                if (cursor < 0) { view.sprite = frames[i]; break; }
            }
        }
    }
}
