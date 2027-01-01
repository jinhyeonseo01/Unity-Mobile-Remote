using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.EnhancedTouch;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
using Touch = UnityEngine.InputSystem.EnhancedTouch.Touch;

/// <summary>
/// Everything worth checking on a remote screen: a marker under every finger, drag to turn and pinch to
/// zoom the cube, a UI button that counts taps with a sound, a moving bar that shows dropped frames, and tilt.
/// Contains no reference to the remote package; it is an ordinary game.
/// </summary>
public sealed class RemoteDemo : MonoBehaviour
{
    readonly List<RectTransform> m_Markers = new List<RectTransform>();
    Transform m_Cube;
    Canvas m_Canvas;
    RectTransform m_Bar;
    Text m_Info;
    Text m_ButtonLabel;
    Sprite m_Circle;
    float m_Zoom = 1;
    int m_Taps;

    void OnEnable() => EnhancedTouchSupport.Enable();
    void OnDisable() => EnhancedTouchSupport.Disable();

    void Start()
    {
        if (Accelerometer.current != null)
            InputSystem.EnableDevice(Accelerometer.current);
        // Made here because a primitive gets the material of whichever render pipeline the project uses.
        m_Cube = GameObject.CreatePrimitive(PrimitiveType.Cube).transform;
        m_Cube.rotation = Quaternion.Euler(20, 35, 0);
        m_Cube.GetComponent<Renderer>().material.color = new Color(1f, 0.45f, 0.25f);
        m_Circle = CreateCircle();
        m_Canvas = new GameObject("Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster)).GetComponent<Canvas>();
        m_Canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        var scaler = m_Canvas.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1080, 1080);
        scaler.matchWidthOrHeight = 0.5f;
        new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));

        m_Info = Label(m_Canvas.transform, 34, TextAnchor.UpperCenter);
        Place(m_Info.rectTransform, new Vector2(0.05f, 0.7f), new Vector2(0.95f, 0.93f));

        m_Bar = Box(m_Canvas.transform, new Color(1f, 0.75f, 0.2f)).rectTransform;

        var button = Box(m_Canvas.transform, new Color(0.2f, 0.5f, 1f));
        Place(button.rectTransform, new Vector2(0.25f, 0.08f), new Vector2(0.75f, 0.16f));
        var speaker = gameObject.AddComponent<AudioSource>();
        var ping = CreatePing();
        button.gameObject.AddComponent<Button>().onClick.AddListener(() =>
        {
            m_ButtonLabel.text = $"Taps: {++m_Taps}";
            speaker.PlayOneShot(ping);
        });
        m_ButtonLabel = Label(button.transform, 44, TextAnchor.MiddleCenter);
        m_ButtonLabel.text = "Tap me";
        Place(m_ButtonLabel.rectTransform, Vector2.zero, Vector2.one);
    }

    void Update()
    {
        var touches = Touch.activeTouches;
        for (var i = 0; i < Mathf.Max(touches.Count, m_Markers.Count); i++)
        {
            if (i == m_Markers.Count)
            {
                var marker = Box(m_Canvas.transform, new Color(1, 1, 1, 0.45f));
                marker.sprite = m_Circle;
                marker.raycastTarget = false;
                marker.rectTransform.sizeDelta = Vector2.one * 190;
                m_Markers.Add(marker.rectTransform);
            }
            m_Markers[i].gameObject.SetActive(i < touches.Count);
            if (i < touches.Count)
                m_Markers[i].position = touches[i].screenPosition;
        }

        if (touches.Count == 1)
        {
            var delta = touches[0].delta * (360f / Screen.height);
            m_Cube.Rotate(delta.y, -delta.x, 0, Space.World);
        }
        else if (touches.Count >= 2)
        {
            Vector2 a = touches[0].screenPosition, b = touches[1].screenPosition;
            var before = Vector2.Distance(a - touches[0].delta, b - touches[1].delta);
            if (before > 1)
                m_Zoom = Mathf.Clamp(m_Zoom * Vector2.Distance(a, b) / before, 0.4f, 2.5f);
        }
        m_Cube.localScale = Vector3.one * m_Zoom;

        var x = Mathf.PingPong(Time.time * 0.5f, 0.9f);
        Place(m_Bar, new Vector2(x, 0.66f), new Vector2(x + 0.1f, 0.67f));

        var tilt = Accelerometer.current?.acceleration.ReadValue() ?? Vector3.zero;
        m_Info.text = $"{Screen.width} x {Screen.height}\n{1 / Mathf.Max(Time.smoothDeltaTime, 0.0001f):0} fps\nFingers: {touches.Count}\nTilt: {tilt.x:0.00}  {tilt.y:0.00}  {tilt.z:0.00}";
    }

    static Image Box(Transform parent, Color color)
    {
        var image = new GameObject("Box", typeof(Image)).GetComponent<Image>();
        image.transform.SetParent(parent, false);
        image.color = color;
        return image;
    }

    static Text Label(Transform parent, int size, TextAnchor anchor)
    {
        var text = new GameObject("Label", typeof(Text)).GetComponent<Text>();
        text.transform.SetParent(parent, false);
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = size;
        text.alignment = anchor;
        text.raycastTarget = false;
        return text;
    }

    static void Place(RectTransform rect, Vector2 min, Vector2 max)
    {
        rect.anchorMin = min;
        rect.anchorMax = max;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }

    static AudioClip CreatePing()
    {
        const int rate = 48000;
        var samples = new float[rate / 4];
        for (var i = 0; i < samples.Length; i++)
            samples[i] = 0.3f * Mathf.Sin(2 * Mathf.PI * 880 * i / rate) * Mathf.Exp(-20f * i / rate);
        var clip = AudioClip.Create("Ping", samples.Length, 1, rate, false);
        clip.SetData(samples, 0);
        return clip;
    }

    static Sprite CreateCircle()
    {
        const int size = 128;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
            {
                var distance = Vector2.Distance(new Vector2(x, y), Vector2.one * (size - 1) / 2);
                texture.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(size / 2f - distance)));
            }
        texture.Apply();
        return Sprite.Create(texture, new Rect(0, 0, size, size), Vector2.one / 2);
    }
}
