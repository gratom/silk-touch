using UnityEngine;

namespace SilkTouch.Managers
{
    /// <summary>
    /// Full-screen IMGUI message shown when saved data can't be loaded. Deliberately independent from the UI
    /// manager and window prefabs (they may expect data that isn't there).
    /// </summary>
    public class DataLoadErrorScreen : MonoBehaviour
    {
        private string message;
        private GUIStyle style;
        private Vector2 scroll;

        public static void Show(string message)
        {
            GameObject go = new GameObject(nameof(DataLoadErrorScreen));
            DontDestroyOnLoad(go);
            go.AddComponent<DataLoadErrorScreen>().message = message;
        }

        private void OnGUI()
        {
            if (style == null)
            {
                style = new GUIStyle(GUI.skin.label)
                {
                    wordWrap = true,
                    fontSize = Mathf.Max(14, Screen.height / 45),
                    alignment = TextAnchor.UpperLeft
                };
                style.normal.textColor = Color.white;
            }

            Rect area = new Rect(Screen.width * 0.05f, Screen.height * 0.05f, Screen.width * 0.9f, Screen.height * 0.9f);
            GUI.color = Color.white;
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.blackTexture);

            GUILayout.BeginArea(area);
            scroll = GUILayout.BeginScrollView(scroll);
            GUILayout.Label(message, style);
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }
    }
}
