namespace Launcher;

/// <summary>
/// A page of the Settings app: its name as Settings titles it, the area it's in (System, Accessibility…), the
/// <c>ms-settings:</c> address that opens it, the ids Windows' Settings search data files settings under for it
/// (see <see cref="SettingsCatalog"/>), and other words people search for it by.
/// </summary>
public sealed record SettingsPage(string Name, string Area, string Uri, string[] PageIds, string[] Words);

/// <summary>
/// The Settings app's pages. Windows has no list of them to read: an <c>ms-settings:</c> address is the only
/// documented way to open a page (learn.microsoft.com, "Launch the Windows Settings app"), so the pages are listed
/// here, by those addresses. The page ids join them to Windows' own search data, whose settings each open their page.
/// Pages for hardware this PC may not have (pen, touch, battery) are listed too; Settings shows them as it does.
/// </summary>
public static class SettingsPages
{
    private const string System = "System";
    private const string Devices = "Bluetooth & devices";
    private const string Network = "Network & internet";
    private const string Personalization = "Personalization";
    private const string Apps = "Apps";
    private const string Accounts = "Accounts";
    private const string Time = "Time & language";
    private const string Gaming = "Gaming";
    private const string Accessibility = "Accessibility";
    private const string Privacy = "Privacy & security";
    private const string Update = "Windows Update";

    public static IReadOnlyList<SettingsPage> All { get; } =
    [
        // System
        Page("System", "", "system"),
        Page("Display", System, "display", ["SettingsPagePCSystemDisplay", "SettingsPagePCSystemDisplayRemote"], "screen", "monitor", "resolution", "brightness", "scale", "orientation"),
        Page("Night light", System, "nightlight", [], "blue light", "warm screen"),
        Page("Advanced display", System, "display-advanced", [], "refresh rate"),
        Page("Graphics", System, "display-advancedgraphics", [], "gpu", "graphics card"),
        Page("Sound", System, "sound", ["SettingsPageAudio"], "audio", "volume", "speakers", "microphone", "output", "input"),
        Page("Volume mixer", System, "apps-volume", [], "app volume"),
        Page("Notifications", System, "notifications", ["SettingsPageAppsNotifications", "SettingsPageAppsNotifications-2"], "do not disturb", "alerts"),
        Page("Focus", System, "quiethours", ["SettingsPageFocus", "SettingsPageQuietHours", "SettingsPageQuietHours2"], "focus assist", "focus session"),
        Page("Power & battery", System, "powersleep", ["SettingsPagePowerAndBattery", "SettingsPageScreenPowerAndSleep"], "power", "sleep", "battery", "screen timeout", "power mode"),
        Page("Battery saver", System, "batterysaver", ["SettingsPageBatterySaver"], "energy saver"),
        Page("Energy recommendations", System, "energyrecommendations", []),
        Page("Storage", System, "storagesense", ["SettingsPageStorageSenseStorageOverview"], "disk space", "free up space", "storage sense"),
        Page("Cleanup recommendations", System, "storagerecommendations", []),
        Page("Disks & volumes", System, "disksandvolumes", [], "drives", "partitions"),
        Page("Nearby sharing", System, "crossdevice", ["SettingsPageSharedExperiences"], "share"),
        Page("Multitasking", System, "multitasking", ["SettingsPageMultiTasking"], "snap", "snap windows", "alt tab", "virtual desktops"),
        Page("Activation", System, "activation", ["SettingsPageActivate"], "product key", "license"),
        Page("Troubleshoot", System, "troubleshoot", ["SettingsPageTroubleshoot"], "troubleshooters", "fix problems"),
        Page("Recovery", System, "recovery", ["SettingsPageRestoreRestore"], "reset this pc", "advanced startup", "go back"),
        Page("Projecting to this PC", System, "project", ["SettingsPageContinuum"], "miracast", "wireless display"),
        Page("Remote Desktop", System, "remotedesktop", ["SettingsPageRemoteDesktop"], "rdp"),
        Page("Clipboard", System, "clipboard", ["SettingsPageClipboard"], "clipboard history"),
        Page("Resume", System, "system-resume", ["SettingsPageResume"], "pick up where you left off"),
        Page("Optional features", System, "optionalfeatures", ["SettingsPageOptionalFeatures", "SettingsPageOptionalFeaturesInSystem"], "windows features"),
        Page("System components", System, "systemcomponents", ["SettingsPageSystemComponents"]),
        Page("Device encryption", System, "deviceencryption", ["SettingsPageDeviceEncryption"], "bitlocker"),
        Page("For developers", System, "developers", ["SettingsPageRestoreDeveloperOptions", "SettingsPageRestoreDeveloperOptionsInSystemPageNonRejuv", "SettingsPageRestoreDeveloperOptionsInSystemPageRejuv"], "developer mode", "dev drive", "sudo"),
        Page("About", System, "about", ["SettingsPageAbout"], "pc name", "rename this pc", "specs", "system info", "windows version", "device specifications"),

        // Bluetooth & devices
        Page("Bluetooth & devices", "", "bluetooth", ["SettingsPageDevices", "SettingsPagePCSystemBluetooth"], "bluetooth", "pair"),
        Page("Devices", Devices, "connecteddevices", ["SettingsPagePCSystemDevices"], "add device"),
        Page("Printers & scanners", Devices, "printers", ["SettingsPageDevicesPrinters"], "printer", "scanner"),
        Page("Mobile devices", Devices, "mobile-devices", ["SettingsPageDevicesMobileDevices"], "phone", "phone link"),
        Page("Cameras", Devices, "camera", ["SettingsPageDevicesCameras"], "webcam"),
        Page("Mouse", Devices, "mousetouchpad", ["SettingsPagePCSystemDeviceSettings"], "pointer speed", "scroll", "primary button"),
        Page("Touchpad", Devices, "devices-touchpad", ["SettingsPageDevicesTouchpad"], "trackpad", "gestures"),
        Page("Touch", Devices, "devices-touch", ["SettingsPageDevicesTouch"], "touch screen"),
        Page("Pen & Windows Ink", Devices, "pen", ["SettingsPageDevicesPen"], "stylus"),
        Page("AutoPlay", Devices, "autoplay", ["SettingsPagePCSystemAutoPlay"]),
        Page("USB", Devices, "usb", ["SettingsPageUsb"]),
        Page("Wheel", Devices, "wheel", ["SettingsPageRadialController"], "surface dial"),
        Page("Dynamic Lighting", Devices, "personalization-lighting", ["SettingsPageDevicesDL"], "rgb"),

        // Network & internet
        Page("Network & internet", "", "network-status", [], "network", "internet", "connection"),
        Page("Wi-Fi", Network, "network-wifi", ["SettingsPageNetworkWiFi"], "wifi", "wireless", "wlan"),
        Page("Ethernet", Network, "network-ethernet", ["SettingsPageNetworkEthernet"], "wired", "lan"),
        Page("VPN", Network, "network-vpn", ["SettingsPageNetworkVPN"]),
        Page("Mobile hotspot", Network, "network-mobilehotspot", ["SettingsPageNetworkMobileHotspot"], "hotspot", "tethering"),
        Page("Airplane mode", Network, "network-airplanemode", ["SettingsPageNetworkAirplaneMode"], "flight mode"),
        Page("Proxy", Network, "network-proxy", ["SettingsPageNetworkProxy"]),
        Page("Dial-up", Network, "network-dialup", ["SettingsPageNetworkDialup"]),
        Page("DirectAccess", Network, "network-directaccess", ["SettingsPageNetworkDirectAccess"]),
        Page("Cellular", Network, "network-cellular", ["SettingsPageNetworkMobileBroadband"], "mobile data", "sim"),
        Page("Advanced network settings", Network, "network-advancedsettings", ["SettingsPageNetworkManageAdapterOptions"], "network adapters", "network reset", "dns"),
        Page("Data usage", Network, "datausage", [], "metered"),

        // Personalization
        Page("Personalization", "", "personalization"),
        Page("Background", Personalization, "personalization-background", ["SettingsPageBackground"], "wallpaper", "desktop background"),
        Page("Colors", Personalization, "colors", ["SettingsPageColors"], "dark mode", "light mode", "accent color", "transparency"),
        Page("Themes", Personalization, "themes", ["SettingsPageThemes"], "desktop icons"),
        Page("Lock screen", Personalization, "lockscreen", ["SettingsPageLockScreen"]),
        Page("Text input", Personalization, "personalization-textinput", ["SettingsPagePersonalizationTextInput"], "touch keyboard", "emoji"),
        Page("Start", Personalization, "personalization-start", ["SettingsPageStart"], "start menu"),
        Page("Taskbar", Personalization, "taskbar", ["SettingsPageTaskbar"], "system tray", "taskbar alignment"),
        Page("Fonts", Personalization, "fonts", ["SettingsPageFonts"]),

        // Apps
        Page("Installed apps", Apps, "appsfeatures", ["SettingsPageAppsSizes", "SettingsPageInstalledApps"], "uninstall", "programs", "apps & features", "add or remove programs"),
        Page("Advanced app settings", Apps, "advanced-apps", ["SettingsPageAdvancedApps"], "app execution aliases"),
        Page("Default apps", Apps, "defaultapps", ["SettingsPageAppsDefaults"], "default browser", "file associations", "open with"),
        Page("Offline maps", Apps, "maps", ["SettingsPageMaps"]),
        Page("Apps for websites", Apps, "appsforwebsites", ["SettingsPageAppsForWebsites"]),
        Page("Video playback", Apps, "videoplayback", ["SettingsPageVideo"], "hdr video"),
        Page("Startup", Apps, "startupapps", ["SettingsPageStartup", "SettingsPageStartup2"], "startup apps"),

        // Accounts
        Page("Accounts", "", "accounts"),
        Page("Your info", Accounts, "yourinfo", ["SettingsPageAccountsPicture"], "account picture", "microsoft account"),
        Page("Email & accounts", Accounts, "emailandaccounts", ["SettingsPageAccountsEmailApp"]),
        Page("Sign-in options", Accounts, "signinoptions", ["SettingsPageSignInOptions"], "password", "pin", "windows hello", "fingerprint", "face recognition", "dynamic lock"),
        Page("Passkeys", Accounts, "savedpasskeys", ["SettingsPagePasskeysManagement"]),
        Page("Family", Accounts, "family-group", ["SettingsPageYourFamilyGroup"]),
        Page("Windows Backup", Accounts, "backup", ["SettingsPageAccountsSync", "SettingsPageRestoreOneBackup"], "backup", "sync"),
        Page("Other users", Accounts, "otherusers", ["SettingsPageOtherUsers", "SettingsPageAccountsUsers"], "add user", "guest"),
        Page("Access work or school", Accounts, "workplace", ["SettingsPageWorkAccess", "SettingsPageNetworkWorkplace"], "work account", "azure ad", "entra", "mdm"),

        // Time & language
        Page("Date & time", Time, "dateandtime", ["SettingsPageTimeRegionDateTime"], "clock", "time zone", "sync time"),
        Page("Language & region", Time, "regionlanguage", ["SettingsPageTimeRegionLanguage"], "language", "region", "display language", "keyboard layout"),
        Page("Typing", Time, "typing", ["SettingsPageTimeRegionKeyboard", "SettingsPageTimeRegionSpelling"], "autocorrect", "spelling", "text suggestions"),
        Page("Speech", Time, "speech", ["SettingsPageSpeech"], "voice"),

        // Gaming
        Page("Game Bar", Gaming, "gaming-gamebar", ["SettingsPageGameBar"], "xbox game bar"),
        Page("Captures", Gaming, "gaming-gamedvr", ["SettingsPageGameDVR"], "screen recording", "game clips"),
        Page("Game Mode", Gaming, "gaming-gamemode", ["SettingsPageGameMode"]),

        // Accessibility
        Page("Accessibility", "", "easeofaccess", [], "ease of access"),
        Page("Text size", Accessibility, "easeofaccess-display", ["SettingsPageEaseOfAccessTextSize"], "font size", "bigger text"),
        Page("Visual effects", Accessibility, "easeofaccess-visualeffects", ["SettingsPageEaseOfAccessVisualEffects"], "animations", "transparency effects", "scrollbars"),
        Page("Mouse pointer and touch", Accessibility, "easeofaccess-mousepointer", ["SettingsPageEaseOfAccessMousePointer"], "cursor size", "pointer size", "pointer color"),
        Page("Text cursor", Accessibility, "easeofaccess-cursor", ["SettingsPageEaseOfAccessTextCursor"]),
        Page("Magnifier", Accessibility, "easeofaccess-magnifier", ["SettingsPageEaseOfAccessMagnifier"], "zoom"),
        Page("Color filters", Accessibility, "easeofaccess-colorfilter", ["SettingsPageEaseOfAccessColorFilter"], "color blindness", "grayscale"),
        Page("Contrast themes", Accessibility, "easeofaccess-highcontrast", ["SettingsPageEaseOfAccessHighContrast"], "high contrast"),
        Page("Narrator", Accessibility, "easeofaccess-narrator", ["SettingsPageEaseOfAccessNarrator", "SettingsPageEaseOfAccessNarratorNS"], "screen reader"),
        Page("Audio", Accessibility, "easeofaccess-audio", ["SettingsPageEaseOfAccessAudio"], "mono audio"),
        Page("Captions", Accessibility, "easeofaccess-closedcaptioning", ["SettingsPageEaseOfAccessClosedCaptioning"], "subtitles", "live captions"),
        Page("Speech", Accessibility, "easeofaccess-speechrecognition", ["SettingsPageEaseOfAccessSpeechRecognition"], "voice access", "voice typing"),
        Page("Keyboard", Accessibility, "easeofaccess-keyboard", ["SettingsPageEaseOfAccessKeyboard"], "sticky keys", "filter keys", "on-screen keyboard"),
        Page("Mouse", Accessibility, "easeofaccess-mouse", ["SettingsPageEaseOfAccessMouse"], "mouse keys"),
        Page("Eye control", Accessibility, "easeofaccess-eyecontrol", ["SettingsPageEaseOfAccessEyeGaze"]),

        // Privacy & security
        Page("Privacy & security", "", "privacy", [], "privacy", "security"),
        Page("Windows Security", Privacy, "windowsdefender", ["SettingsPageWindowsDefender"], "antivirus", "defender", "firewall"),
        Page("Find my device", Privacy, "findmydevice", ["SettingsPageFindMyDevice"]),
        Page("General", Privacy, "privacy-general", ["SettingsPagePrivacyGeneral"], "advertising id"),
        Page("Speech", Privacy, "privacy-speech", ["SettingsPagePrivacySpeech"], "online speech recognition"),
        Page("Inking & typing personalization", Privacy, "privacy-speechtyping", ["SettingsPagePrivacyPersonalization"]),
        Page("Diagnostics & feedback", Privacy, "privacy-feedback", ["SettingsPagePrivacySIUFSettings"], "telemetry", "diagnostic data"),
        Page("Activity history", Privacy, "privacy-activityhistory", ["SettingsPagePrivacyActivityHistory", "SettingsPagePrivacyActivityHistory2"]),
        Page("Search permissions", Privacy, "search-permissions", ["SettingsPageSearchPermissionsAndHistory"], "safesearch", "search history"),
        Page("Searching Windows", Privacy, "cortana-windowssearch", ["SettingsPageSearchIndex"], "indexing", "search index"),
        Page("Location", Privacy, "privacy-location", ["SettingsPagePrivacyLocation", "SettingsPagePrivacyLocation2"], "gps"),
        Page("Camera", Privacy, "privacy-webcam", ["SettingsPagePrivacyWebcam"], "webcam access"),
        Page("Microphone", Privacy, "privacy-microphone", ["SettingsPagePrivacyMicrophone"], "microphone access"),
        Page("Voice activation", Privacy, "privacy-voiceactivation", ["SettingsPagePrivacyVoiceActivation"]),
        Page("Notifications", Privacy, "privacy-notifications", ["SettingsPagePrivacyNotifications"]),
        Page("Account info", Privacy, "privacy-accountinfo", ["SettingsPagePrivacyAccountInfo"]),
        Page("Contacts", Privacy, "privacy-contacts", ["SettingsPagePrivacyContacts"]),
        Page("Calendar", Privacy, "privacy-calendar", ["SettingsPagePrivacyCalendar"]),
        Page("Phone calls", Privacy, "privacy-phonecalls", ["SettingsPagePrivacyPhoneCall", "SettingsPagePrivacyPhoneCall2"]),
        Page("Call history", Privacy, "privacy-callhistory", ["SettingsPagePrivacyCallHistory"]),
        Page("Email", Privacy, "privacy-email", ["SettingsPagePrivacyEmail"]),
        Page("Tasks", Privacy, "privacy-tasks", ["SettingsPagePrivacyTasks"]),
        Page("Messaging", Privacy, "privacy-messaging", ["SettingsPagePrivacyMessaging", "SettingsPagePrivacyMessaging2"]),
        Page("Radios", Privacy, "privacy-radios", ["SettingsPagePrivacyRadios", "SettingsPagePrivacyRadios2"]),
        Page("Other devices", Privacy, "privacy-customdevices", ["SettingsPagePrivacyCustomPeripherals", "SettingsPagePrivacyCustomPeripherals2"]),
        Page("App diagnostics", Privacy, "privacy-appdiagnostics", ["SettingsPagePrivacyAppDiagnostics", "SettingsPagePrivacyAppDiagnostics2"]),
        Page("Automatic file downloads", Privacy, "privacy-automaticfiledownloads", ["SettingsPagePrivacyAppRequestedDownloads"]),
        Page("Documents", Privacy, "privacy-documents", ["SettingsPagePrivacyDocuments"]),
        Page("Downloads folder", Privacy, "privacy-downloadsfolder", ["SettingsPagePrivacyDownloadsFolder"]),
        Page("Music library", Privacy, "privacy-musiclibrary", ["SettingsPagePrivacyMusicLibrary"]),
        Page("Pictures", Privacy, "privacy-pictures", ["SettingsPagePrivacyPictures"]),
        Page("Videos", Privacy, "privacy-videos", ["SettingsPagePrivacyVideos"]),
        Page("File system", Privacy, "privacy-broadfilesystemaccess", ["SettingsPagePrivacyBroadFileSystemAccess"]),
        Page("Screenshots and apps", Privacy, "privacy-graphicscaptureprogrammatic", ["SettingsPagePrivacyGraphicsCaptureProgrammatic"]),
        Page("Screenshot borders", Privacy, "privacy-graphicscapturewithoutborder", ["SettingsPagePrivacyGraphicsCaptureWithoutBorder"]),
        Page("Motion", Privacy, "privacy-motion", ["SettingsPagePrivacyMotionData"]),
        Page("Eye tracker", Privacy, "privacy-eyetracker", ["SettingsPagePrivacyGaze"]),
        Page("Presence sensing", Privacy, "privacy-presencesensing", ["SettingsPagePrivacyHumanPresence"]),
        Page("Background apps", Privacy, "privacy-backgroundapps", ["SettingsPagePrivacyBackgroundApps"]),

        // Windows Update
        Page("Windows Update", "", "windowsupdate", ["SettingsPageRestoreMusUpdate"], "updates", "check for updates"),
        Page("Update history", Update, "windowsupdate-history", [], "installed updates"),
        Page("Advanced options", Update, "windowsupdate-options", [], "active hours", "optional updates"),
        Page("Delivery Optimization", Update, "delivery-optimization", []),
        Page("Windows Insider Program", Update, "windowsinsider", ["SettingsPageFlights"], "insider", "preview builds"),
    ];

    private static SettingsPage Page(string name, string area, string page, string[]? pageIds = null, params string[] words) =>
        new(name, area, "ms-settings:" + page, pageIds ?? [], words);
}
