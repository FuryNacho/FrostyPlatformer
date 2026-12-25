#nullable enable
namespace FrostyPlatformer.States
{
    /// <summary>Editorns korta meddelande, till exempel "Saved". Slocknar av sig självt.</summary>
    internal sealed class EditorMessage
    {
        private const float Duration = 2.0f;

        private string _text = "";
        private float  _timeLeft;

        /// <summary>Texten som ska synas nu, eller null när den har slocknat.</summary>
        public string? Visible => _timeLeft > 0f ? _text : null;

        public void Show(string text)
        {
            _text     = text;
            _timeLeft = Duration;
        }

        public void Tick(float deltaTime)
        {
            if (_timeLeft > 0f) _timeLeft -= deltaTime;
        }
    }
}
