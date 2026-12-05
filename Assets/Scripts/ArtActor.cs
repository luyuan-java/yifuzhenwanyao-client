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
            frames = new Sprite[row.frames.Length];
            for (int i = 0; i < frames.Length; i++) frames[i] = ArtCatalog.Sprite(row.frames[i]);
            ArtCatalog.ApplySprite(view, frames[0]);
            boundTexture = frames[0] != null ? frames[0].texture : null;
            float height = row.staticVisibleHeightPx / 128f;
            baseScale = Vector3.one * row.displayHeight / Mathf.Max(height, .01f);
            transform.localScale = baseScale;
            singleFrameBob = frames.Length <= 1 || (frames.Length > 1 && frames[0] == frames[1]);
            ready = true;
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
            view.sortingOrder = 1000 - Mathf.RoundToInt(transform.position.y * 100);
            if (animator != null && animator.runtimeAnimatorController != null)
            {
                animator.SetBool("Walking", walking);
                animator.speed = playbackSpeed;
                return;
            }
            if (!walking)
            {
                clock = 0;
                view.sprite = frames[0];
                if (singleFrameBob)
                {
                    transform.localScale = baseScale;
                    transform.localRotation = Quaternion.identity;
                }
                return;
            }
            if (singleFrameBob)
            {
                clock += Time.deltaTime * playbackSpeed * 9f;
                float bob = Mathf.Sin(clock);
                transform.localScale = new Vector3(baseScale.x * (1f - bob * 0.03f), baseScale.y * (1f + bob * 0.04f), baseScale.z);
                transform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Cos(clock * 0.5f) * 3.2f);
                view.sprite = frames[0];
                return;
            }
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
