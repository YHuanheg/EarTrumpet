namespace EarTrumpet.UI.ViewModels
{
    public class EarTrumpetCommunitySettingsPageViewModel : SettingsPageViewModel
    {
        private readonly AppSettings _settings;
        public bool UseLogarithmicVolume
        {
            get => _settings.UseLogarithmicVolume;
            set => _settings.UseLogarithmicVolume = value;
        }

        public bool LightweightMode
        {
            get => _settings.LightweightMode;
            set
            {
                if (_settings.LightweightMode != value)
                {
                    _settings.LightweightMode = value;
                    RaisePropertyChanged(nameof(LightweightMode));
                }
            }
        }
        
        public EarTrumpetCommunitySettingsPageViewModel(AppSettings settings) : base(null)
        {
            _settings = settings;
            Title = Properties.Resources.CommunitySettingsPageText;
            Glyph = "\xE902";
        }
    }
}