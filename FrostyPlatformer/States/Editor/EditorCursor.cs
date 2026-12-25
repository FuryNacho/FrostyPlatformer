#nullable enable
using FrostyPlatformer.Systems;

namespace FrostyPlatformer.States
{
    /// <summary>
    /// Editorns enda markör. Musen och vänster spak flyttar samma markör, den som rördes senast vinner.
    /// Musknapp och handkontrollens A/X räknas som samma knapp.
    /// </summary>
    internal sealed class EditorCursor
    {
        private const float StickSpeed = 160.0f;   // punkter i sekunden vid fullt utslag

        private readonly IInputProvider _input;

        private float _x, _y;   // decimaler, annars kommer spaken ingenstans vid små utslag
        private int   _lastMouseX, _lastMouseY;
        private bool  _mouseMoved;

        public EditorCursor(IInputProvider input) => _input = input;

        public int X => (int)_x;
        public int Y => (int)_y;

        /// <summary>Vänster musknapp eller A.</summary>
        public bool PrimaryDown      => _input.IsMouseLeftDown     || _input.IsEditorPrimaryDown;
        public bool PrimaryPressed   => _input.IsMouseLeftPressed  || _input.IsEditorPrimaryPressed;

        /// <summary>Höger musknapp eller X.</summary>
        public bool SecondaryDown    => _input.IsMouseRightDown    || _input.IsEditorSecondaryDown;
        public bool SecondaryPressed => _input.IsMouseRightPressed || _input.IsEditorSecondaryPressed;

        public void MoveToMouse()
        {
            _x = _lastMouseX = _input.MouseX;
            _y = _lastMouseY = _input.MouseY;
        }

        /// <summary>
        /// Ser efter om musen rörts. Körs varje bild, även när markören står still under listan och dialogen,
        /// annars skulle en gammal musrörelse ta markören från spaken när de stängs.
        /// </summary>
        public void WatchMouse()
        {
            _mouseMoved = _input.MouseX != _lastMouseX || _input.MouseY != _lastMouseY
                       || _input.IsMouseLeftDown || _input.IsMouseRightDown;
            _lastMouseX = _input.MouseX;
            _lastMouseY = _input.MouseY;
        }

        public void Move(float deltaTime, int screenWidth, int screenHeight)
            => (_x, _y) = EditorMath.UpdateCursor(
                _x, _y, _mouseMoved, _input.MouseX, _input.MouseY,
                _input.LeftStickX, _input.LeftStickY, StickSpeed, deltaTime,
                screenWidth - 1, screenHeight - 1);
    }
}
