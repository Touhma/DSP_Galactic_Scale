using UnityEngine;
using UnityEngine.UI;

namespace GalacticScale
{
    public class GSUIInput : MonoBehaviour
    {
        public InputField _input;
        public Text _textText;
        public Text _labelText;
        public Text _hintText;
        public Input input;

        public GSOptionCallback OnChange;
        public GSOptionCallback OnEndEdit;

        public string Hint
        {
            get => _hintText.text;
            set => _hintText.text = value;
        }

        public string Label
        {
            get => _labelText.text;
            set => _labelText.text = value;
        }

        public string Value
        {
            get => _textText.text;
            set => _textText.text = value;
        }

        public void OnInputChange(string value)
        {
            // GS2.Log(value);
            Value = value;
            OnChange?.Invoke(value);
        }

        public void OnInputEndEdit(string value)
        {
            // GS2.Log(value);
            Value = value;
            OnEndEdit?.Invoke(value);
        }

        private void Awake()
        {
            if (_input == null) _input = GetComponentInChildren<InputField>(true);
            if (_input != null)
            {
                _input.customCaretColor = true;
                _input.caretColor = Color.white;
                if (_input.caretWidth < 2) _input.caretWidth = 2;
                if (_input.caretBlinkRate <= 0f) _input.caretBlinkRate = 0.85f;
                _input.selectionColor = new Color(0.24f, 0.52f, 0.82f, 0.45f);
            }
        }

        private void LateUpdate()
        {
            if (_input == null) _input = GetComponentInChildren<InputField>(true);
            if (_input == null || !_input.isFocused) return;

            var count = _input.transform.childCount;
            var maxNonCaret = -1;
            for (var i = 0; i < count; i++)
            {
                var name = _input.transform.GetChild(i).name;
                if (name != "Caret" && !name.EndsWith("Input Caret"))
                    maxNonCaret = i;
            }
            for (var i = maxNonCaret - 1; i >= 0; i--)
            {
                var child = _input.transform.GetChild(i);
                if (child.name == "Caret" || child.name.EndsWith("Input Caret"))
                {
                    child.SetAsLastSibling();
                    var cr = child.GetComponent<CanvasRenderer>();
                    if (cr != null) cr.cullTransparentMesh = false;
                }
            }
        }

        public void initialize(GSUI options)
        {
            //GS2.Log("Initializing");
            Label = options.Label;
            Hint = options.Hint;
            // Value = (string)options.Data;
            OnChange = options.callback;
            //options.postfix?.Invoke();
        }
    }
}