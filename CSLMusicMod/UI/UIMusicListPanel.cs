using AlgernonCommons.Translation;
using AlgernonCommons.UI;
using ColossalFramework;
using ColossalFramework.IO;
using ColossalFramework.UI;
using CSLMusicMod.Helpers;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace CSLMusicMod.UI
{
    /// <summary>
    /// UI of the music list panel
    /// </summary>
    public class UIMusicListPanel : UIPanel
    {
        private bool m_Initialized = false;

        //UILabel m_LabelCurrentMusic;
        private UIListBox m_MusicList;

        //Texture atlas

        //Settings UI
        private SavedFloat m_MusicAudioVolume = new SavedFloat(Settings.musicAudioVolume,
            Settings.gameSettingsFile,
            DefaultSettings.musicAudioVolume, true);
        private UIPanel m_Header;
        private UISlider m_VolumeSlider;
        private UIButton m_NextTrack;
        private UITextField m_Filter;
        private UIButton m_ClearFilter;
        private UIButton m_ButtonSortAscending;
        private UIButton m_ButtonSortDescending;
        private UIButton m_Close;
        private UILabel m_RadioChannelInfo;
        private UISlider m_ProgressSlider;

        // Additional options UI
        private int m_AdditionalButtonCount = 0;
        private static UIButton m_TopShowMusicList;
        private static UIButton m_TopNextTrack;
        internal static UIButton m_TopOpenStationDirectory;

        private bool m_SortAscending = true;

        private List<RadioContentInfo> m_CurrentContent = new List<RadioContentInfo>();

        private bool Filtered
        {
            get
            {
                return m_Filter.text.Trim() != "";
            }
        }
        [ReflectionHelper.UsedReflection]
        public override void Start()
        {
            base.Start();

            Vector2 screenResolution = GetUIView().GetScreenResolution();

            backgroundSprite = "MenuPanel2";
            wrapLayout = true;
            width = 500;
            height = screenResolution.y - 120 - 100;
            isVisible = false;
            canFocus = true;
            isInteractive = true;
            m_ZIndex = -100;
            disabledClickSound = UIView.GetAView().defaultDisabledClickSound;
            opacity = 0.9f;

            var muteButton = ReflectionHelper.GetPrivateField<UIMultiStateButton>(RadioPanelHelper.CurrentRadioPanel, "m_muteButton");
            var radioPanel = RadioPanelHelper.m_radioPanel.Value;

            InitializeShowMusicPanelButton(muteButton, radioPanel);
            InitializeTopNextTrackButton(muteButton, radioPanel);
            InitializeOpenStationDirectoryButton(muteButton, radioPanel);

            //Add header
            InitializeHeaderToolbar();

            //Add list
            InitializeMusicList();
            RebuildList();

            LoadPanelPosition();

            if (Mathf.Abs(m_VolumeSlider.value / 100f - m_MusicAudioVolume.value) > 0.01f)
            {
                m_VolumeSlider.value = m_MusicAudioVolume.value * 100f;
            }

            m_Initialized = true;
            Singleton<AudioManager>.instance.m_radioContentChanged += RadioContentChanged;
        }

        public void LoadPanelPosition()
        {
            var view = UIView.GetAView();

            absolutePosition = MusicUI.SavedPanelPosition.x >= 0f
                ? MusicUI.SavedPanelPosition
                : new Vector3(Mathf.Floor(view.GetScreenResolution().x - width - 10), Mathf.Floor(view.GetScreenResolution().y - height - 120));

            // Ensure panel is fully visible on screen (in case of e.g. UI scaling changes).
            float clampedXpos = Mathf.Clamp(absolutePosition.x, 0f, view.fixedWidth - width);
            float clampedYpos = Mathf.Clamp(absolutePosition.y, 0f, view.fixedHeight - height);
            absolutePosition = new Vector2(clampedXpos, clampedYpos);
        }

        private void RadioContentChanged()
        {
            RebuildList();
        }

        public override void OnDestroy()
        {
            Singleton<AudioManager>.instance.m_radioContentChanged -= RadioContentChanged;

            base.OnDestroy();
        }

        protected override void OnVisibilityChanged()
        {
            base.OnVisibilityChanged();
            if (!isVisible)
            {
                // Don't save the position until the panel is fully initialized,
                // otherwise the default (unpositioned) location would clobber
                // the saved position before LoadPanelPosition() gets to read it.
                if (m_Initialized)
                {
                    MusicUI.SavedPanelPosition = absolutePosition;
                    ModOptions.SaveSettings();
                }
                return;
            }

            LoadPanelPosition();
            // Bring the radio panel to the front
            if (RadioPanelHelper.CurrentRadioPanel != null)
            {
                var panel = RadioPanelHelper.m_radioPanel.Value;
                var list = RadioPanelHelper.m_radioList.Value;

                panel?.BringToFront();
                list?.BringToFront();

                SendToBack();
            }

            UpdateValues();
        }

        private void RebuildList()
        {
            AudioManager mgr = Singleton<AudioManager>.instance;

            ushort activechannel = AudioManagerHelper.m_activeRadioChannel.Value;

            //Debug.Log("Selected active channel " + activechannel + " of " + mgr.m_radioChannelCount);

            //Dictionary<RadioContentInfo, String> entrytexts = new Dictionary<RadioContentInfo, string>();

            if (activechannel > 0)
            {
                RadioChannelData channeldata = mgr.m_radioChannels[activechannel];
                RadioChannelInfo info = channeldata.Info;

                m_CurrentContent.Clear();

                if (info != null)
                {
                    // Only show supported content entries
                    HashSet<RadioContentInfo.ContentType> supported_content = new HashSet<RadioContentInfo.ContentType>();

                    foreach (var state in info.m_stateChain)
                    {
                        supported_content.Add(state.m_contentType);
                    }

                    for (uint i = 0; i < PrefabCollection<RadioContentInfo>.PrefabCount(); ++i)
                    {
                        var c = PrefabCollection<RadioContentInfo>.GetPrefab(i);

                        if (c == null)
                            continue;
                        if (c.m_radioChannels == null)
                            continue;

                        if (supported_content.Contains(c.m_contentType) && c.m_radioChannels.Contains(info))
                        {
                            //entrytexts[c] = GetEntryTextFor(c);

                            //if(!IsFiltered(entrytexts[c]))
                            if (!IsFiltered(AudioManagerHelper.GetContentName(c)))
                            {
                                m_CurrentContent.Add(c);
                            }
                        }
                    }
                }

                m_RadioChannelInfo.isVisible = m_CurrentContent.Count == 0;

                m_RadioChannelInfo.text = Filtered ? Translations.Translate("NO_RESULTS") : Translations.Translate("NOT_RADIO");
                //Debug.Log(m_CurrentContent.Count + " entries ");
            }

            SortList();
        }

        private string GetEntryTextFor(RadioContentInfo content)
        {
            var nameBuilder = new System.Text.StringBuilder();

            if (ModOptions.Instance.EnableDisabledContent && ModOptions.Instance.ImprovedDisableContentUI)
                nameBuilder.Append(!AudioManagerHelper.ContentIsEnabled(content) ? "<sprite ContentUnchecked> " : "<sprite ContentChecked> ");
            else if (!AudioManagerHelper.ContentIsEnabled(content))
                nameBuilder.Append("<sprite ContentDisabled> ");

            var currentContentData = AudioManagerHelper.GetActiveContentInfo()?.Info;
            if (currentContentData == content)
                nameBuilder.Append("<sprite Playing>");

            switch (content.m_contentType)
            {
                case RadioContentInfo.ContentType.Blurb:
                    nameBuilder.Append("<sprite Blurb> ");
                    break;
                case RadioContentInfo.ContentType.Broadcast:
                    nameBuilder.Append("<sprite Broadcast> ");
                    break;
                case RadioContentInfo.ContentType.Commercial:
                    nameBuilder.Append("<sprite Commercial> ");
                    break;
                case RadioContentInfo.ContentType.Music:
                    nameBuilder.Append("<sprite Music> ");
                    break;
                case RadioContentInfo.ContentType.Talk:
                    nameBuilder.Append("<sprite Talk> ");
                    break;
            }
            nameBuilder.Append(AudioManagerHelper.GetContentName(content));

            return nameBuilder.ToString();
        }

        private void RefreshListWidget()
        {
            float scroll = m_MusicList.scrollPosition;

            m_MusicList.items = m_CurrentContent.Select(content => GetEntryTextFor(content)).ToArray();

            //Restore the scroll position
            try
            {
                m_MusicList.scrollPosition = scroll;
            }
            catch (Exception)
            {
            }
        }
        private void SortList()
        {
            m_CurrentContent.Sort((x, y) =>
                m_SortAscending
                ? string.Compare(AudioManagerHelper.GetContentName(x), AudioManagerHelper.GetContentName(y), false, DesktopHelper.CorrectedCultureInfo)
                : string.Compare(AudioManagerHelper.GetContentName(y), AudioManagerHelper.GetContentName(x), false, DesktopHelper.CorrectedCultureInfo));
            RefreshListWidget();
        }

        private void UpdateValues()
        {
            if (m_Initialized)
            {
                //_enable_Playlist_random.isChecked = SettingsManager.ModOptions.RandomTrackSelection;               
                m_VolumeSlider.value = m_MusicAudioVolume.value * 100f; //I use x100 because it failed with 0..1?

            }
        }

        private void InitializeHeaderToolbarVolumeSlider()
        {
            m_VolumeSlider = AddUIComponent<UISlider>();
            m_VolumeSlider.relativePosition = new Vector3(15, 22);
            m_VolumeSlider.width = 100;
            m_VolumeSlider.height = 10;
            //_MusicVolumeSlider.backgroundSprite = "GenericPanelLight";
            //_MusicVolumeSlider.color = new Color32(255, 255, 255, 100);
            m_VolumeSlider.minValue = 0;
            m_VolumeSlider.maxValue = 100;
            m_VolumeSlider.tooltip = Translations.Translate("VOLUMESLIDER");

            UIPanel thumb = m_VolumeSlider.AddUIComponent<UIPanel>();
            thumb.width = 15;
            thumb.height = 15;
            thumb.backgroundSprite = "GenericProgressBarFill";

            UIPanel fill = m_VolumeSlider.AddUIComponent<UIPanel>();
            fill.backgroundSprite = "GenericProgressBarFill";
            //fill.color = new Color32(79, 210, 233, 255);
            m_VolumeSlider.fillIndicatorObject = fill;

            m_VolumeSlider.thumbObject = thumb;
            m_VolumeSlider.eventValueChanged += delegate (UIComponent component, float value)
            {
                if (m_IsDisposing)
                    return;

                //I use x100 because it failed with 0..1?
                value /= 100f;

                if (Math.Abs(m_MusicAudioVolume.value - value) > 0.01f)
                    m_MusicAudioVolume.value = value;

                if (fill.width < 10)
                    fill.Hide();
                else fill.Show();
            };
        }

        private void InitializeHeaderToolbarNextTrackButton()
        {
            m_NextTrack = AddUIComponent<UIButton>();
            m_NextTrack.width = 36;
            m_NextTrack.height = 36;
            m_NextTrack.relativePosition = new Vector3(130, 10);
            m_NextTrack.tooltip = $"{Translations.Translate("SHOUTCUT_NEXTTRACK")} ({ModOptions.Instance.ShortcutNextTrack.Encode()})";

            m_NextTrack.atlas = TextureHelper.ListAtlas;
            m_NextTrack.normalFgSprite = "Next";
            m_NextTrack.color = m_NextTrack.focusedColor = new Color32(225, 225, 225, 255);
            m_NextTrack.hoveredColor = new Color32(255, 255, 255, 255);

            m_NextTrack.eventClick += buttonNextTrackClicked;
        }

        private void InitializeHeaderToolbarSortAscendingButton()
        {
            m_ButtonSortAscending = AddUIComponent<UIButton>();
            m_ButtonSortAscending.width = 36;
            m_ButtonSortAscending.height = 36;
            m_ButtonSortAscending.relativePosition = new Vector3(130 + 40, 10);
            m_ButtonSortAscending.tooltip = Translations.Translate("SORT_ASCEND");

            m_ButtonSortAscending.atlas = TextureHelper.ListAtlas;
            m_ButtonSortAscending.normalFgSprite = "SortAscending";
            m_ButtonSortAscending.color = new Color32(225, 225, 225, 255);
            m_ButtonSortAscending.hoveredColor = new Color32(255, 255, 255, 255);

            m_ButtonSortAscending.eventClick += delegate (UIComponent component, UIMouseEventParameter eventParam)
            {
                m_SortAscending = true;
                SortList();
            };
        }

        private void InitializeHeaderToolbarSortDescendingButton()
        {
            m_ButtonSortDescending = AddUIComponent<UIButton>();
            m_ButtonSortDescending.width = 36;
            m_ButtonSortDescending.height = 36;
            m_ButtonSortDescending.relativePosition = new Vector3(130 + 40 * 2, 10);
            m_ButtonSortDescending.tooltip = Translations.Translate("SORT_DESCEND");

            m_ButtonSortDescending.atlas = TextureHelper.ListAtlas;
            m_ButtonSortDescending.normalFgSprite = "SortDescending";
            m_ButtonSortDescending.color = new Color32(225, 225, 225, 255);
            m_ButtonSortDescending.hoveredColor = new Color32(255, 255, 255, 255);

            m_ButtonSortDescending.eventClick += delegate (UIComponent component, UIMouseEventParameter eventParam)
            {
                m_SortAscending = false;
                SortList();
            };
        }

        private void InitializeHeaderToolbarFilterBar()
        {
            m_Filter = AddUIComponent<UITextField>();
            m_Filter.width = width - 130 - 40 - 36 - 10 - 10 - 36 * 2 - 10;
            m_Filter.height = 36;
            m_Filter.relativePosition = new Vector3(130 + 40 + 10 + 36 * 2, 10);
            m_Filter.padding = new RectOffset(6, 6, 3, 3);
            m_Filter.builtinKeyNavigation = true;
            m_Filter.isInteractive = true;
            m_Filter.readOnly = false;
            m_Filter.horizontalAlignment = UIHorizontalAlignment.Left;
            m_Filter.verticalAlignment = UIVerticalAlignment.Middle;
            m_Filter.selectionSprite = "EmptySprite";
            m_Filter.selectionBackgroundColor = new Color32(0, 172, 234, 255);
            m_Filter.normalBgSprite = "TextFieldPanel";
            m_Filter.disabledTextColor = new Color32(0, 0, 0, 128);
            m_Filter.color = new Color32(60, 60, 60, 255);
            m_Filter.textColor = Color.gray;
            m_Filter.padding = new RectOffset(6, 6, 9, 9);

            m_ClearFilter = AddUIComponent<UIButton>();
            m_ClearFilter.width = 22;
            m_ClearFilter.height = 22;
            m_ClearFilter.relativePosition = m_Filter.relativePosition + new Vector3(7 + m_Filter.width - 36, 7);
            m_ClearFilter.atlas = TextureHelper.ListAtlas;
            m_ClearFilter.normalFgSprite = "Search";
            m_ClearFilter.hoveredColor = new Color32(255, 255, 255, 128);

            m_Filter.eventTextChanged += filterTextChanged;
            m_ClearFilter.eventClick += (_, e) => m_Filter.text = "";
        }

        private void InitializeHeaderToolbarCloseButton()
        {
            m_Close = AddUIComponent<UIButton>();
            m_Close.width = 36;
            m_Close.height = 36;
            m_Close.relativePosition = new Vector3(width - 10 - 36, 10);
            m_Close.tooltip = $"{Translations.Translate("CLOSE_PANEL")} ({ModOptions.Instance.ShortcutOpenRadioPanel.Encode()})";

            m_Close.atlas = TextureHelper.ListAtlas;
            m_Close.normalFgSprite = "Close";
            m_Close.color = m_Close.focusedColor = new Color32(225, 225, 225, 255);
            m_Close.hoveredColor = new Color32(255, 255, 255, 255);

            m_Close.eventClicked += buttonCloseClicked;
        }

        private void InitializeHeaderToolbarProgressSlider()
        {
            m_ProgressSlider = AddUIComponent<UISlider>();
            m_ProgressSlider.relativePosition = UILayout.PositionUnder(m_Header, -5f);
            m_ProgressSlider.width = 500;
            m_ProgressSlider.height = 10;
            m_ProgressSlider.minValue = 0;
            m_ProgressSlider.maxValue = 100;

            UIPanel thumb = m_ProgressSlider.AddUIComponent<UIPanel>();
            thumb.name = "thumb";
            thumb.width = 15;
            thumb.height = 15;
            thumb.backgroundSprite = "GenericProgressBarFill";

            UIPanel fill = m_ProgressSlider.AddUIComponent<UIPanel>();
            fill.name = "fill";
            fill.backgroundSprite = "GenericProgressBarFill";
            m_ProgressSlider.fillIndicatorObject = fill;

            m_ProgressSlider.thumbObject = thumb;
            m_ProgressSlider.eventValueChanged += delegate (UIComponent component, float value)
            {
                if (m_IsDisposing)
                    return;

                value /= 100f;

                if (AudioManagerHelper.GetCurrentTrackProgress(out var time, out var length, out _))
                {
                    if (Mathf.Abs(time / length - value) > 0.01f)
                        AudioManagerHelper.SetTrackProgress(value * length);
                }

                if (fill.width < 10)
                    fill.Hide();
                else fill.Show();
            };
        }
        private void InitializeHeaderToolbar()
        {
            //Header background
            {
                m_Header = AddUIComponent<UIPanel>();
                m_Header.relativePosition = Vector3.zero;
                m_Header.width = width;
                m_Header.height = 60;
                m_Header.backgroundSprite = "GenericTab";
            }
            // Drag
            {
                var dragHandle = m_Header.AddUIComponent<UIDragHandle>();
                dragHandle.size = m_Header.size;
                dragHandle.relativePosition = Vector3.zero;
                dragHandle.target = this;
                dragHandle.SendToBack();
            }
            InitializeHeaderToolbarVolumeSlider();
            InitializeHeaderToolbarNextTrackButton();
            InitializeHeaderToolbarSortAscendingButton();
            InitializeHeaderToolbarSortDescendingButton();
            InitializeHeaderToolbarFilterBar();
            InitializeHeaderToolbarCloseButton();
            InitializeHeaderToolbarProgressSlider();
        }


        private void InitializeShowMusicPanelButton(UIMultiStateButton muteButton, UIPanel radioPanel)
        {
            var tooltip = $"{Translations.Translate("SHOW_PLAYLIST")} ({ModOptions.Instance.ShortcutOpenRadioPanel.Encode()})";
            if (m_TopShowMusicList != null)
            {
                m_TopShowMusicList.tooltip = tooltip;
                return;
            }

            m_TopShowMusicList = radioPanel.AddUIComponent<UIButton>();
            m_TopShowMusicList.name = "ShowMusicListButton";

            if (muteButton != null)
            {
                m_TopShowMusicList.position = muteButton.position + new Vector3((muteButton.size.x + 5) + (m_AdditionalButtonCount++ * (muteButton.size.y + 5)), 0);
                m_TopShowMusicList.size = new Vector2(muteButton.size.y, muteButton.size.y);
            }
            else
            {
                m_TopShowMusicList.position = new Vector3(95f, -8f);
                m_TopShowMusicList.size = new Vector2(16f, 16f);
            }

            m_TopShowMusicList.atlas = TextureHelper.ListAtlas;
            m_TopShowMusicList.normalFgSprite = "Menu";
            m_TopShowMusicList.color = m_TopShowMusicList.focusedColor = new Color32(225, 225, 225, 255);
            m_TopShowMusicList.hoveredColor = new Color32(255, 255, 255, 255);
            m_TopShowMusicList.tooltip = tooltip;
            m_TopShowMusicList.Show();

            m_TopShowMusicList.eventClick += TopShowMusicListOnEventClick;
        }

        private void TopShowMusicListOnEventClick(UIComponent uiComponent, UIMouseEventParameter param)
        {
            ModOptions.Instance.MusicListVisible = !ModOptions.Instance.MusicListVisible;
        }

        private void InitializeTopNextTrackButton(UIMultiStateButton muteButton, UIPanel radioPanel)
        {
            var tooltip = $"{Translations.Translate("SHOUTCUT_NEXTTRACK")} ({ModOptions.Instance.ShortcutNextTrack.Encode()})";
            if (m_TopNextTrack != null)
            {
                m_TopNextTrack.tooltip = tooltip;
                return;
            }

            m_TopNextTrack = radioPanel.AddUIComponent<UIButton>();
            m_TopNextTrack.name = "NextTrackButton";

            if (muteButton != null)
            {
                m_TopNextTrack.position = muteButton.position + new Vector3((muteButton.size.x + 5) + (m_AdditionalButtonCount++ * (muteButton.size.y + 5)), 0);
                m_TopNextTrack.size = new Vector2(muteButton.size.y, muteButton.size.y);
            }
            else
            {
                m_TopNextTrack.position = new Vector3(115f, -8f);
                m_TopNextTrack.size = new Vector2(16f, 16f);
            }

            m_TopNextTrack.atlas = TextureHelper.ListAtlas;
            m_TopNextTrack.normalFgSprite = "Next";
            m_TopNextTrack.color = m_TopNextTrack.focusedColor = new Color32(225, 225, 225, 255);
            m_TopNextTrack.hoveredColor = new Color32(255, 255, 255, 255);
            m_TopNextTrack.tooltip = tooltip;
            m_TopNextTrack.Show();

            m_TopNextTrack.eventClick += buttonNextTrackClicked;
        }

        private void InitializeOpenStationDirectoryButton(UIMultiStateButton muteButton, UIPanel radioPanel)
        {
            if (m_TopOpenStationDirectory != null)
            {
                m_TopOpenStationDirectory.tooltip = Translations.Translate("BUTTON_OPENDIR");
                m_TopOpenStationDirectory.isVisible = ModOptions.Instance.EnableOpenStationDirButton;
                return;
            }

            m_TopOpenStationDirectory = radioPanel.AddUIComponent<UIButton>();
            m_TopOpenStationDirectory.name = "OpenStationDir";

            if (muteButton != null)
            {
                m_TopOpenStationDirectory.position = muteButton.position + new Vector3((muteButton.size.x + 5) + (m_AdditionalButtonCount++ * (muteButton.size.y + 5)), 0);
                m_TopOpenStationDirectory.size = new Vector2(muteButton.size.y, muteButton.size.y);
            }
            else
            {
                m_TopOpenStationDirectory.position = new Vector3(135f, -8f);
                m_TopOpenStationDirectory.size = new Vector2(16f, 16f);
            }

            m_TopOpenStationDirectory.atlas = TextureHelper.ListAtlas;
            m_TopOpenStationDirectory.normalFgSprite = "Open";
            m_TopOpenStationDirectory.color = m_TopOpenStationDirectory.focusedColor = new Color32(225, 225, 225, 255);
            m_TopOpenStationDirectory.hoveredColor = new Color32(255, 255, 255, 255);
            m_TopOpenStationDirectory.tooltip = Translations.Translate("BUTTON_OPENDIR");
            m_TopOpenStationDirectory.isVisible = ModOptions.Instance.EnableOpenStationDirButton;

            m_TopOpenStationDirectory.eventClick += TopOpenStationDirectoryOnEventClick;

        }

        private void TopOpenStationDirectoryOnEventClick(UIComponent uiComponent, UIMouseEventParameter uiMouseEventParameter)
        {
            var data = AudioManagerHelper.GetActiveChannelData();
            if (data != null)
            {
                var info = AudioManagerHelper.GetUserChannelInfo(data.Value.Info);
                var dir = DataLocation.gameContentPath;

                if (info != null)
                {
                    dir = info.m_DefinitionDirectory;
                }

                DesktopHelper.OpenFileExternally(dir);
            }
        }

        private void buttonNextTrackClicked(UIComponent component, UIMouseEventParameter eventPara) => AudioManagerHelper.NextTrack();

        private void musicEntrySelected(UIComponent component, int value)
        {
            if (ModOptions.Instance.EnableDisabledContent && ModOptions.Instance.ImprovedDisableContentUI)
            {
                Vector3 mouse = Input.mousePosition / component.GetUIView().inputScale;
                Vector3 diff = mouse - component.absolutePosition;

                if (diff.x <= 20)
                {
                    musicEntryEnableDisable(component, value);
                    return;
                }

            }

            RadioContentInfo info = m_CurrentContent[value];

            if (!AudioManagerHelper.ContentIsEnabled(info))
            {
                if (ModOptions.Instance.ImprovedDisableContentUI)
                    AudioManager.instance.PlaySound(disabledClickSound);
                return;
            }
            AudioManagerHelper.SwitchToContent(info);
        }


        private void musicEntryEnableDisable(UIComponent component, int value)
        {
            RadioContentInfo info = m_CurrentContent[value];
            AudioManagerHelper.SetContentEnabled(info, !AudioManagerHelper.ContentIsEnabled(info));
            RefreshListWidget();
        }

        private void filterTextChanged(UIComponent component, string value)
        {
            m_ClearFilter.normalFgSprite = !Filtered ? "Search" : "Clear";
            RebuildList();
        }

        private void buttonCloseClicked(UIComponent component, UIMouseEventParameter eventParam) => RadioPanelHelper.CurrentRadioPanel.HideRadio();

        private void InitializeMusicList()
        {
            m_MusicList = AddUIComponent<UIListBox>();

            m_MusicList.width = width - 34;
            m_MusicList.height = height - 60 - 20;
            m_MusicList.relativePosition = new Vector3(10, 60 + 10);
            m_MusicList.textColor = new Color32(150, 150, 150, 255);
            m_MusicList.itemHighlight = "ListEntryNormal";
            m_MusicList.itemHover = "ListEntryHover";
            m_MusicList.itemHeight = 32;
            m_MusicList.itemPadding = new RectOffset(0, 0, 4, 4);
            m_MusicList.tooltip = ModOptions.Instance.EnableDisabledContent && !ModOptions.Instance.ImprovedDisableContentUI ? Translations.Translate("DISABLE_CONT_CHECKBOXES_TIP") : "";
            m_MusicList.zOrder = -50;
            m_MusicList.atlas = TextureHelper.ListAtlas;
            m_MusicList.processMarkup = true;
            //m_MusicList.animateHover = true;

            m_MusicList.Show();

            InitializeMusicListChannelInfo();

            UIScrollbar scrollbar = UIScrollbars.AddScrollbar(m_MusicList);
            scrollbar.relativePosition = new Vector3(width - 15 - 15f, 0);
            scrollbar.height = m_MusicList.height;
            m_MusicList.scrollbar = scrollbar;

            //UpdateMusicList();

            m_MusicList.eventItemClicked += musicEntrySelected;
            m_MusicList.eventItemDoubleClicked += musicEntryDoubleClick;
        }

        private void musicEntryDoubleClick(UIComponent component, int value)
        {
            if (ModOptions.Instance.EnableDisabledContent && !ModOptions.Instance.ImprovedDisableContentUI)
            {
                musicEntryEnableDisable(component, value);
            }
        }

        private void InitializeMusicListChannelInfo()
        {
            m_RadioChannelInfo = AddUIComponent<UILabel>();
            m_RadioChannelInfo.relativePosition = new Vector3(10, 60 + 10);
            m_RadioChannelInfo.autoSize = false;
            m_RadioChannelInfo.wordWrap = true;
            m_RadioChannelInfo.textColor = Color.white;
            m_RadioChannelInfo.text = Translations.Translate("NOT_RADIO");
            m_RadioChannelInfo.width = width - 20;
            m_RadioChannelInfo.Show();
        }
        private bool IsFiltered(string entrytext) => Filtered && !entrytext.ToLower().Contains(m_Filter.text.ToLower());

        public string ShortenString(string str, int size)
        {
            var diff = str.Length - size;

            return diff > 0 ? str.Substring(0, str.Length - diff - 4) + " ..." : str;
        }
        internal void UpdateVolumeSliderTooltip()
        {
            if (m_VolumeSlider != null && m_VolumeSlider.containsMouse)
            {
                m_VolumeSlider.tooltip = $"{Translations.Translate("VOLUMESLIDER")} ({m_VolumeSlider.value} %)";
                m_VolumeSlider.RefreshTooltip();
            }
        }
        internal void UpdateProgressSlider()
        {
            if (m_ProgressSlider != null)
            {
                if (AudioManagerHelper.GetCurrentTrackProgress(out var time, out var length, out var progress))
                {
                    m_ProgressSlider.Show();
                    m_ProgressSlider.value = time / length * 100f;
                    if (m_ProgressSlider.containsMouse)
                    {
                        m_ProgressSlider.tooltip = progress;
                        m_ProgressSlider.RefreshTooltip();
                    }
                }
                else
                {
                    m_ProgressSlider.Hide();
                }
            }
        }
    }
}
