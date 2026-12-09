using System;
using System.Collections.Generic;
using Ember.Table;
using Game.Table.Generated;
using Game.UI.Editor;
using UnityEditor;
using UnityEngine;

namespace Game.Narrative.Editor
{
    /// <summary>
    /// 静态缩略图渲染舞台：把正式阅读页 Prefab 实例化到隐藏宿主，用一支隐藏的正交相机渲染进固定 RenderTexture，
    /// 再缩放到缩略图尺寸读取成 <see cref="Texture2D"/>。
    /// 不使用 <see cref="PreviewRenderUtility"/>：它在 IMGUI 容器里取图不稳定，且会牵动 TMP 的帧末字体更新。
    /// 默认关闭页面上的 TMP 文本组件，避免字体图集重建触发资产重导入（"Importer … generated inconsistent result"）。
    /// 不启动 <see cref="NovelSession"/>、不播放音频。
    /// </summary>
    public sealed class NarrativeStepPreviewStage : IDisposable
    {
        #region 内部参数
        private static readonly Vector2 Pixels = new(1920, 1080);
        private readonly GameObject _host;
        private readonly Camera _camera;
        private readonly RenderTexture _target;
        private readonly List<Behaviour> _texts = new();
        private readonly List<bool> _textEnabled = new();
        private NovelPlaybackView _view;
        private bool _disposed;
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private static Sprite LoadSprite(NarrativeTableCatalog catalog, NovelCommandKind kind, string key)
        {
            if (catalog == null || !catalog.TryResolve(kind, key, out string path)) return null;
            return NovelPlaybackStory.LoadAsset<Sprite>(path);
        }

        // 不直接引用 TMPro：Game.Narrative.Editor 没有该程序集引用；按类型全名收集即可。
        private void CollectTexts(GameObject root)
        {
            foreach (var behaviour in root.GetComponentsInChildren<Behaviour>(true))
            {
                string name = behaviour.GetType().FullName ?? string.Empty;
                if (name != "TMPro.TextMeshProUGUI" && name != "TMPro.TextMeshPro" && name != "TMPro.TMP_Text") continue;
                _texts.Add(behaviour);
                _textEnabled.Add(behaviour.enabled);
                behaviour.enabled = false;
            }
        }

        private void SetTextVisible(bool visible)
        {
            for (int i = 0; i < _texts.Count; i++)
                if (_texts[i]) _texts[i].enabled = visible && _textEnabled[i];
        }

        private void Apply(NarrativeStepPreviewState state, NarrativeTableCatalog catalog, bool showText)
        {
            _view.ClearVisuals();
            _view.SetOpacity(NovelTargetKind.Stage, default, 1);
            if (!state.BackgroundCleared && !string.IsNullOrEmpty(state.BackgroundKey))
            {
                var background = LoadSprite(catalog, NovelCommandKind.Background, state.BackgroundKey);
                if (background)
                    _view.Visual(new NovelCommand("preview-background", NovelCommandKind.Background, resourceKey: state.BackgroundKey), background, 1);
            }
            _view.SetOpacity(NovelTargetKind.Background, default, Mathf.Clamp01(state.BackgroundOpacity));
            foreach (var actor in state.Actors)
            {
                if (string.IsNullOrEmpty(actor.ResourceKey)) continue;
                var sprite = LoadSprite(catalog, NovelCommandKind.Character, actor.ResourceKey);
                if (!sprite) continue;
                var visual = new NovelVisualState
                {
                    Kind = NovelCommandKind.Character, Slot = actor.Slot, InstanceId = actor.InstanceId,
                    Key = actor.ResourceKey, Opacity = Mathf.Clamp01(actor.Opacity), Scale = actor.Scale,
                    Rotation = actor.Rotation, Mirror = actor.Mirror, Layer = actor.Layer, Brightness = actor.Brightness
                };
                if (actor.PositionMode == NovelPositionMode.Normalized)
                    visual.Offset = actor.Position - _view.NamedPosition(actor.Slot);
                _view.Visual(new NovelCommand("preview-" + actor.Slot, NovelCommandKind.Character,
                    resourceKey: actor.ResourceKey, instanceId: actor.InstanceId, slot: actor.Slot), sprite, 1);
                _view.ApplyActor(visual, Vector2.zero, 0);
            }
            _view.SetOpacity(NovelTargetKind.Stage, default, Mathf.Clamp01(state.StageOpacity));
            _view.SetCamera(state.CameraOffset, state.CameraZoom <= 0 ? 1 : state.CameraZoom);
            if (state.CoverVisible) _view.SetCover(state.CoverColor, state.CoverWholeReader);
            _view.SetStoryDialogueVisible(state.DialogueVisible);
            if (showText && (!string.IsNullOrEmpty(state.Text) || !string.IsNullOrEmpty(state.Speaker)))
            {
                var say = new NovelCommand("preview-say", NovelCommandKind.Say, text: state.Text,
                    characterId: state.SpeakerCharacterId, textMode: state.TextMode);
                _view.PrepareText(say, 0);
                _view.ShowText(state.Speaker, int.MaxValue);
            }
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        public NarrativeStepPreviewStage()
        {
            _host = new GameObject("NarrativeStepPreviewHost") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                var prefab = NovelGameplayLayoutWindow.LoadReaderPreviewPrefab();
                if (!prefab) throw new InvalidOperationException("找不到正式阅读页 Prefab。");
                var root = UnityEngine.Object.Instantiate(prefab, _host.transform, false);
                var cameraObject = new GameObject("NarrativeStepPreviewCamera") { hideFlags = HideFlags.HideAndDontSave };
                cameraObject.transform.SetParent(_host.transform, false);
                _camera = cameraObject.AddComponent<Camera>();
                _camera.enabled = false;
                _camera.orthographic = true;
                _camera.orthographicSize = Pixels.y / 2f;
                _camera.transform.position = new Vector3(0, 0, -10);
                _camera.transform.rotation = Quaternion.identity;
                _camera.nearClipPlane = .1f; _camera.farClipPlane = 100f;
                _camera.clearFlags = CameraClearFlags.SolidColor;
                _camera.backgroundColor = Color.black;
                _camera.allowHDR = false; _camera.allowMSAA = false;
                _target = new RenderTexture((int)Pixels.x, (int)Pixels.y, 24, RenderTextureFormat.ARGB32)
                { hideFlags = HideFlags.HideAndDontSave, antiAliasing = 1 };
                _target.Create();
                _camera.targetTexture = _target;
                _view = new NovelPlaybackView(root, _camera, Pixels);
                _camera.orthographicSize = _view.CanvasSize.y / 2f;
                CollectTexts(root);
            }
            catch
            {
                if (_target) { _target.Release(); UnityEngine.Object.DestroyImmediate(_target); }
                if (_host) UnityEngine.Object.DestroyImmediate(_host);
                throw;
            }
        }

        /// <summary>同步渲染一张静态缩略图；调用方负责销毁返回的纹理。</summary>
        public Texture2D Render(NarrativeStepPreviewState state, NarrativeTableCatalog catalog, int width, int height, bool showText = false)
        {
            if (_disposed || _view == null || state == null) return null;
            int w = Mathf.Max(16, width), h = Mathf.Max(9, height);
            SetTextVisible(showText);
            Apply(state, catalog, showText);
            _view.Flush();
            _camera.orthographicSize = _view.CanvasSize.y / 2f;
            _camera.Render();
            var small = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32);
            try
            {
                Graphics.Blit(_target, small);
                var previous = RenderTexture.active;
                RenderTexture.active = small;
                var texture = new Texture2D(w, h, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
                texture.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                texture.Apply(false, false);
                RenderTexture.active = previous;
                return texture;
            }
            finally { RenderTexture.ReleaseTemporary(small); }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            try { _view?.Dispose(); }
            finally
            {
                _view = null;
                if (_camera) { _camera.targetTexture = null; }
                if (_target) { _target.Release(); UnityEngine.Object.DestroyImmediate(_target); }
                if (_host) UnityEngine.Object.DestroyImmediate(_host);
                _texts.Clear(); _textEnabled.Clear();
            }
        }
        #endregion
    }

    /// <summary>步骤序列与放大预览共享一份导表目录；加载失败只报一次，不逐帧重试。</summary>
    public static class NarrativeStepPreviewTables
    {
        #region 内部参数
        private static EmberTableEngine _engine;
        private static NarrativeTableCatalog _catalog;
        public static string Error { get; private set; }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        public static NarrativeTableCatalog Load(bool reload = false)
        {
            if (_catalog != null && !reload) return _catalog;
            Release();
            try
            {
                var engine = new EmberTableEngine();
                var catalog = GameTables.CreateCatalog();
                var bytes = new Dictionary<string, byte[]>();
                foreach (var entry in catalog.Entries)
                {
                    var asset = Resources.Load<TextAsset>(entry.ResourcePath);
                    if (!asset) throw new InvalidOperationException("缺少导表产物：" + entry.ResourcePath);
                    bytes.Add(entry.TableId, asset.bytes);
                }
                if (!engine.Load(catalog, bytes).Succeeded) throw new InvalidOperationException("导表产物加载失败，请在配置表中心检查导出。");
                _engine = engine;
                _catalog = new NarrativeTableCatalog(engine.Database);
                // 与运行期同一套解析：缩略图的文本、说话人与皮肤都和正式阅读页一致。
                NovelLocalization.Install(_catalog); NovelSkin.Install(_catalog);
                Error = null;
                return _catalog;
            }
            catch (Exception exception)
            {
                Release();
                Error = exception.Message;
                return null;
            }
        }

        public static void Release()
        {
            _engine?.Dispose(); _engine = null; _catalog = null;
        }
        #endregion
    }
}
