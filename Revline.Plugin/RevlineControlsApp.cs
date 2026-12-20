using CommonAPI.Phone;
using Revline.Common;
using Reptile;
using Reptile.Phone;
using TMPro;

namespace Revline.Plugin
{
    public class RevlineControlsApp : CustomApp
    {
        private static readonly RevlineControl[] Controls =
        {
            RevlineControl.Accelerate,
            RevlineControl.Brake,
            RevlineControl.SwapUI,
            RevlineControl.HornItem,
            RevlineControl.HopLeft,
            RevlineControl.HopRight,
            RevlineControl.CameraDistance,
            RevlineControl.ReverseCamera
        };

        internal static RevlineControl SelectedControl { get; private set; }

        private SimplePhoneButton[] _controlButtons;

        public override bool Available => false;

        public override void OnAppInit()
        {
            base.OnAppInit();
            CreateIconlessTitleBar("Controls");
            ScrollView = PhoneScrollView.Create(this);

            var restoreButton = PhoneUIUtility.CreateSimpleButton("<color=red>Restore Defaults</color>");
            restoreButton.OnConfirm += () =>
            {
                PlayerData.Instance.RestoreDefaultControls();
                PlayerData.Instance.Save();
                RefreshLabels();
            };
            ScrollView.AddButton(restoreButton);

            _controlButtons = new SimplePhoneButton[Controls.Length];
            for (var i = 0; i < Controls.Length; i++)
            {
                var control = Controls[i];
                var button = PhoneUIUtility.CreateSimpleButton("");
                button.OnConfirm += () =>
                {
                    SelectedControl = control;
                    MyPhone.OpenApp(typeof(RevlineControlInputApp));
                };
                ScrollView.AddButton(button);
                _controlButtons[i] = button;
            }
            RefreshLabels();
        }

        public override void OnAppEnable()
        {
            base.OnAppEnable();
            RefreshLabels();
        }

        private void RefreshLabels()
        {
            if (_controlButtons == null)
                return;
            for (var i = 0; i < Controls.Length; i++)
            {
                var button = _controlButtons[i];
                if (button == null)
                    continue;
                var inputId = PlayerData.GetControlInput(Controls[i]);
                var color = inputId == PlayerData.DefaultControlInputs[(int)Controls[i]] ? "green" : "red";
                var label = GetControlName(Controls[i]) + ": <color=" + color + ">" + GetInputName(inputId) + "</color>";
                if (button.Label.text != label)
                    button.Label.text = label;
            }
        }

        internal static string GetControlName(RevlineControl control)
        {
            switch (control)
            {
                case RevlineControl.Accelerate: return "Gas";
                case RevlineControl.Brake: return "Brake";
                case RevlineControl.SwapUI: return "Swap UI";
                case RevlineControl.HornItem: return "Horn / Item";
                case RevlineControl.HopLeft: return "Hop Left";
                case RevlineControl.HopRight: return "Hop Right";
                case RevlineControl.CameraDistance: return "Camera Distance";
                case RevlineControl.ReverseCamera: return "Reverse Camera";
                default: return control.ToString();
            }
        }

        internal static string GetInputName(int inputId)
        {
            switch (inputId)
            {
                case TRInputId.jump: return "Jump";
                case TRInputId.trick1: return "Trick 1";
                case TRInputId.trick2: return "Trick 2";
                case TRInputId.trick3: return "Trick 3";
                case TRInputId.switchStyle: return "Movestyle";
                case TRInputId.spray: return "Spray";
                case TRInputId.boost: return "Boost";
                case TRInputId.slide: return "Slide";
                default: return inputId.ToString();
            }
        }
    }

    public class RevlineControlInputApp : CustomApp
    {
        private const string TitlePlaceholder = "Control";
        private TextMeshProUGUI _titleLabel;
        private SimplePhoneButton[] _inputButtons;

        public override bool Available => false;

        public override void OnAppInit()
        {
            base.OnAppInit();
            CreateIconlessTitleBar(TitlePlaceholder);
            foreach (var text in GetComponentsInChildren<TextMeshProUGUI>(true))
            {
                if (text.text == TitlePlaceholder)
                {
                    _titleLabel = text;
                    break;
                }
            }
            ScrollView = PhoneScrollView.Create(this);

            var inputs = PlayerData.DefaultControlInputs;
            _inputButtons = new SimplePhoneButton[inputs.Length];
            for (var i = 0; i < inputs.Length; i++)
            {
                var inputId = inputs[i];
                var button = PhoneUIUtility.CreateSimpleButton("");
                button.OnConfirm += () =>
                {
                    PlayerData.Instance.SetControlInput(RevlineControlsApp.SelectedControl, inputId);
                    PlayerData.Instance.Save();
                    RefreshLabels();
                };
                ScrollView.AddButton(button);
                _inputButtons[i] = button;
            }
        }

        public override void OnAppEnable()
        {
            base.OnAppEnable();
            if (_titleLabel != null)
                _titleLabel.text = RevlineControlsApp.GetControlName(RevlineControlsApp.SelectedControl);
            RefreshLabels();
        }

        private void RefreshLabels()
        {
            if (_inputButtons == null)
                return;
            var selectedInput = PlayerData.GetControlInput(RevlineControlsApp.SelectedControl);
            var inputs = PlayerData.DefaultControlInputs;
            for (var i = 0; i < inputs.Length; i++)
            {
                var button = _inputButtons[i];
                if (button == null)
                    continue;
                var label = RevlineControlsApp.GetInputName(inputs[i]);
                if (inputs[i] == selectedInput)
                    label += " <color=green>[ON]</color>";
                RevlineYesNoNotification.SetActionGlyphText(button.Label, inputs[i], label);
            }
        }
    }
}
