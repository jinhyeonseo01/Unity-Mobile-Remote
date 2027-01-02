using Clerin.UnityRemote.PlayMode;
using UnityEditor;
using UnityEngine.UIElements;

namespace Clerin.UnityRemote
{
    /// <summary>Says where the component comes from, as it appears on an object of the user's game.</summary>
    [CustomEditor(typeof(EditorSoundTap))]
    sealed class EditorSoundTapInspector : Editor
    {
        public override VisualElement CreateInspectorGUI() => new HelpBox(
            "[Editor] Mobile Remote added this to send the game's sound to the phone. It goes away when Play ends. " +
            "It is never saved with the scene and never part of a build.", HelpBoxMessageType.Info);
    }
}
