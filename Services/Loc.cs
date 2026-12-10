using System.Globalization;

namespace OnyxColor.Services;

/// <summary>
/// Full TR / EN / ES localization with automatic Windows OS UI language detection.
/// </summary>
public static class Loc
{
    public static string CurrentCode { get; private set; } = "en";

    public static string DetectSystemLanguage()
    {
        string iso = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.ToLowerInvariant();
        return iso switch
        {
            "tr" => "tr",
            "es" => "es",
            _ => "en"
        };
    }

    public static void SetLanguage(string settingValue)
    {
        CurrentCode = string.Equals(settingValue, "auto", StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(settingValue)
            ? DetectSystemLanguage()
            : settingValue.ToLowerInvariant() switch
            {
                "tr" => "tr",
                "es" => "es",
                _ => "en"
            };
    }

    public static string T(string key)
    {
        if (Strings.TryGetValue(key, out var entry))
        {
            return CurrentCode switch
            {
                "tr" => entry.Tr,
                "es" => entry.Es,
                _ => entry.En
            };
        }
        return key;
    }

    private static readonly Dictionary<string, (string Tr, string En, string Es)> Strings = new()
    {
        // Header & Status
        ["active"] = ("Aktif", "Active", "Activo"),
        ["bypass"] = ("Devre Dışı", "Bypassed", "Desactivado"),
        ["profile_prefix"] = ("Profil", "Profile", "Perfil"),
        ["custom"] = ("Özel", "Custom", "Personalizado"),
        ["game_prefix"] = ("Oyun", "Game", "Juego"),
        ["minimize_tip"] = ("Sistem tepsisine küçült", "Minimize to system tray", "Minimizar a la bandeja"),
        ["close_tip"] = ("Kapat", "Close", "Cerrar"),

        // Preset Bar Actions
        ["save_preset"] = ("+ Kaydet", "+ Save", "+ Guardar"),
        ["save_btn"] = ("Kaydet", "Save", "Guardar"),
        ["import"] = ("İçe Aktar", "Import", "Importar"),
        ["export"] = ("Dışa Aktar", "Export", "Exportar"),
        ["reset_tip"] = ("Tüm renk ayarlarını varsayılana sıfırla", "Reset all color settings to default", "Restablecer todos los colores"),
        ["imported"] = ("İçe aktarıldı", "Imported", "Importado"),
        ["exported"] = ("Dışa aktarıldı", "Exported", "Exportado"),

        // Tabs
        ["tab_color"] = ("Renk", "Color", "Color"),
        ["tab_channels"] = ("RGB & Eğri", "RGB & Curve", "RGB y Curva"),
        ["tab_games"] = ("Oyunlar", "Games", "Juegos"),
        ["tab_display"] = ("Ekran & Filtre", "Display & Filters", "Pantalla y Filtros"),
        ["tab_system"] = ("Sistem", "Settings", "Ajustes"),

        // Tab 1: Color
        ["sec_core"] = ("TEMEL RENK & DIGITAL VIBRANCE", "CORE COLOR & DIGITAL VIBRANCE", "COLOR BASE Y DIGITAL VIBRANCE"),
        ["sec_core_hint"] = ("0–300% • Genişletilmiş Oyun Aralığı", "0–300% • Extended Gaming Range", "0–300% • Rango Gaming Extendido"),
        ["sl_vibrance"] = ("Digital Vibrance (Doygunluk)", "Digital Vibrance (Saturation)", "Digital Vibrance (Saturación)"),
        ["sl_exposure"] = ("Pozlama (Exposure EV)", "Exposure (EV)", "Exposición (EV)"),
        ["sl_brightness"] = ("Parlaklık", "Brightness", "Brillo"),
        ["sl_contrast"] = ("Kontrast", "Contrast", "Contraste"),
        ["sl_gamma"] = ("Donanım Gama (16-bit LUT)", "Hardware Gamma (16-bit LUT)", "Gamma de Hardware (LUT 16-bit)"),

        ["sec_wb"] = ("BEYAZ DENGESİ & TON", "WHITE BALANCE & TONE", "BALANCE DE BLANCOS Y TONO"),
        ["sl_temp"] = ("Renk Sıcaklığı (Kelvin)", "Color Temperature (Kelvin)", "Temperatura de Color (Kelvin)"),
        ["sl_hue"] = ("Renk Tonu (Hue)", "Hue Shift", "Matiz (Hue)"),
        ["sl_tint"] = ("Tint (Yeşil / Macenta)", "Tint (Green / Magenta)", "Tinte (Verde / Magenta)"),
        ["sl_bluelight"] = ("Mavi Işık Filtresi", "Blue Light Filter", "Filtro de Luz Azul"),

        // Tab 2: RGB & Curve
        ["sec_lut_curve"] = ("OYUN TON EĞRİSİ & BLACK EQUALIZER (DONANIM LUT)", "GAMING TONE CURVE & BLACK EQUALIZER (HARDWARE LUT)", "CURVA TONAL Y BLACK EQUALIZER (LUT HARDWARE)"),
        ["sl_shadow"] = ("Gölge Yükseltme (FPS Black Equalizer)", "Shadow Boost (FPS Black Equalizer)", "Realce de Sombras (Black Equalizer)"),
        ["sl_scurve"] = ("Sinematik S-Eğrisi Kontrastı", "Filmic S-Curve Contrast", "Contraste Curva-S Fílmica"),
        ["sl_black"] = ("Siyah Seviyesi (Black Level)", "Black Level", "Nivel de Negros"),
        ["sl_white"] = ("Beyaz Tavanı (White Level)", "White Level", "Nivel de Blancos"),

        ["sec_rgb_gamma"] = ("KANAL BAZLI GAMA (R / G / B LUT)", "PER-CHANNEL GAMMA (R / G / B LUT)", "GAMMA POR CANAL (R / G / B LUT)"),
        ["sl_r_gamma"] = ("Kırmızı Gama", "Red Gamma", "Gamma Rojo"),
        ["sl_g_gamma"] = ("Yeşil Gama", "Green Gamma", "Gamma Verde"),
        ["sl_b_gamma"] = ("Mavi Gama", "Blue Gamma", "Gamma Azul"),

        ["sec_rgb_gain"] = ("RGB KAZANÇ (GAIN)", "RGB GAIN", "GANANCIA RGB"),
        ["sl_r_gain"] = ("Kırmızı Kazanç", "Red Gain", "Ganancia Roja"),
        ["sl_g_gain"] = ("Yeşil Kazanç", "Green Gain", "Ganancia Verde"),
        ["sl_b_gain"] = ("Mavi Kazanç", "Blue Gain", "Ganancia Azul"),

        ["sec_rgb_offset"] = ("RGB OFSET (LIFT)", "RGB OFFSET (LIFT)", "DESPLAZAMIENTO RGB (LIFT)"),
        ["sl_r_off"] = ("Kırmızı Ofset", "Red Offset", "Desplazamiento Rojo"),
        ["sl_g_off"] = ("Yeşil Ofset", "Green Offset", "Desplazamiento Verde"),
        ["sl_b_off"] = ("Mavi Ofset", "Blue Offset", "Desplazamiento Azul"),

        // Tab 3: Games
        ["game_auto_title"] = ("Otomatik Oyun Profili Geçişi (0% CPU)", "Automatic Game Profile Switching (0% CPU)", "Cambio Automático de Perfil en Juegos (0% CPU)"),
        ["game_auto_sub"] = ("Oyun açıldığında özel profilini uygular, Alt+Tab yapınca masaüstüne döner", "Applies game profile on focus and restores desktop profile on Alt+Tab", "Aplica el perfil al enfocar el juego y restaura el escritorio al volver"),
        ["game_osd_title"] = ("Oyun İçi Minimal OSD Bildirimi", "Minimal In-Game OSD Notification", "Notificación OSD Minimalista en Juego"),
        ["game_osd_sub"] = ("Odağı çalmadan sağ üstte aktif profil / doygunluk değişimini gösterir", "Click-through non-activating pill showing profile/vibrance changes", "Aviso discreto sin robar foco al cambiar perfil o vibrance"),
        ["desktop_fallback"] = ("Masaüstü Dönüş Profili", "Desktop Fallback Profile", "Perfil de Escritorio"),
        ["sec_game_add"] = ("OYUN TESPİTİ & KURAL EKLE", "GAME DISCOVERY & ADD RULE", "DETECCIÓN DE JUEGOS Y NUEVA REGLA"),
        ["scan_games"] = ("PC Oyunlarını Tara", "Scan Installed Games", "Escanear Juegos del PC"),
        ["pick_running"] = ("Çalışan Pencere", "Running Window", "Ventana Activa"),
        ["browse_exe"] = (".exe Seç", "Browse .exe", "Buscar .exe"),
        ["add_btn"] = ("+ Ekle", "+ Add", "+ Añadir"),
        ["game_add_hint"] = ("Steam, Epic Games ve Riot Games otomatik taranır • Her oyun için 'Özel Ayar' yapabilirsiniz", "Automatically scans Steam, Epic & Riot • Click 'Custom' on any game to tune its own profile", "Escanea Steam, Epic y Riot automáticamente • Pulsa 'Personalizar' para ajustar cada juego"),
        ["sec_game_list"] = ("TESPİT EDİLEN & TANIMLI OYUNLAR", "DETECTED & CONFIGURED GAMES", "JUEGOS DETECTADOS Y CONFIGURADOS"),
        ["btn_customize"] = ("Özel Ayar", "Custom", "Ajustar"),
        ["custom_profile_tag"] = ("★ Özel Ayar", "★ Custom", "★ Propio"),
        ["editing_banner"] = ("Oyun Özel Ayarı Düzenleniyor", "Editing Custom Game Profile", "Editando Perfil del Juego"),
        ["save_finish"] = ("Kaydet & Bitir", "Save & Done", "Guardar y Salir"),
        ["cancel"] = ("Vazgeç", "Cancel", "Cancelar"),
        ["scan_result"] = ("oyun tarandı", "games scanned", "juegos escaneados"),

        // Tab 4: Display & Filters
        ["sec_monitor"] = ("HEDEF MONİTÖR (DONANIM LUT & DDC/CI)", "TARGET MONITOR (HARDWARE LUT & DDC/CI)", "MONITOR OBJETIVO (LUT HARDWARE Y DDC/CI)"),
        ["refresh"] = ("Yenile", "Refresh", "Actualizar"),
        ["all_monitors"] = ("Tüm Monitörler (Senkron)", "All Monitors (Synced)", "Todos los Monitores (Sincronizados)"),
        ["monitor_note"] = ("Not: 5×5 DWM Renk Matrisi tüm masaüstüne uygulanır; Donanım LUT ve DDC/CI seçili monitöre uygulanır.", "Note: The 5×5 DWM Color Matrix applies across the desktop; Hardware LUT & DDC/CI target the selected monitor.", "Nota: La matriz DWM 5×5 se aplica al escritorio; LUT Hardware y DDC/CI al monitor seleccionado."),
        ["sec_ddc"] = ("FİZİKSEL MONİTÖR KONTROLÜ (DDC/CI)", "PHYSICAL MONITOR CONTROL (DDC/CI)", "CONTROL FÍSICO DEL MONITOR (DDC/CI)"),
        ["sl_ddc_b"] = ("Donanım Arka Işık (Backlight)", "Hardware Backlight Brightness", "Brillo de Retroiluminación (Hardware)"),
        ["sl_ddc_c"] = ("Donanım Monitör Kontrastı", "Hardware Monitor Contrast", "Contraste de Hardware del Monitor"),
        ["ddc_query"] = ("Sorgulanıyor...", "Querying...", "Consultando..."),
        ["ddc_connected"] = ("Bağlı", "Connected", "Conectado"),
        ["ddc_unsupported"] = ("Bu panel DDC/CI desteklemiyor", "DDC/CI not supported on this panel", "Este panel no soporta DDC/CI"),
        ["sec_filters"] = ("RENK FİLTRELERİ, FPS & ERİŞİLEBİLİRLİK", "COLOR FILTERS, FPS & ACCESSIBILITY", "FILTROS DE COLOR, FPS Y ACCESIBILIDAD"),

        ["flt_none"] = ("Normal", "Normal", "Normal"),
        ["flt_enemy"] = ("Düşman Vurgulama (FPS)", "Enemy Highlight (FPS)", "Resaltar Enemigos (FPS)"),
        ["flt_gray"] = ("Monokrom", "Monochrome", "Monocromo"),
        ["flt_inv"] = ("Ters Çevir", "Invert", "Invertir"),
        ["flt_sepia"] = ("Sepya", "Sepia", "Sepia"),
        ["flt_protan"] = ("Protanopi Destek", "Protanopia Assist", "Asistencia Protanopía"),
        ["flt_deutan"] = ("Deuteranopi Destek", "Deuteranopia Assist", "Asistencia Deuteranopía"),
        ["flt_tritan"] = ("Tritanopi Destek", "Tritanopia Assist", "Asistencia Tritanopía"),

        // Tab 5: System
        ["sec_sys"] = ("ARKAPLAN, BAŞLANGIÇ & DİL", "BACKGROUND, STARTUP & LANGUAGE", "SEGUNDO PLANO, INICIO E IDIOMA"),
        ["lang_title"] = ("Uygulama Dili", "Application Language", "Idioma de la Aplicación"),
        ["lang_sub"] = ("Otomatik mod bilgisayarınızın Windows diline göre Türkçe, İngilizce veya İspanyolca seçer", "Auto mode follows your Windows display language (Turkish, English, Spanish)", "El modo automático sigue el idioma de Windows (Español, Inglés, Turco)"),
        ["lang_auto"] = ("Otomatik (Sistem Dili)", "Auto (System Language)", "Automático (Idioma del Sistema)"),
        ["sys_startup_t"] = ("Windows ile Otomatik Başlat", "Start Automatically with Windows", "Iniciar Automáticamente con Windows"),
        ["sys_startup_s"] = ("PC açıldığında renk profilini otomatik uygular", "Applies your saved color profile on boot", "Aplica tu perfil de color al encender el PC"),
        ["sys_startmin_t"] = ("Başlangıçta Tepsiye Küçült", "Start Minimized in System Tray", "Iniciar Minimizado en la Bandeja"),
        ["sys_startmin_s"] = ("Pencere açmadan doğrudan görev çubuğu tepsisinde sessiz başlar", "Launches silently in the taskbar tray without opening the window", "Se inicia en silencio en la bandeja sin abrir ventana"),
        ["sys_close_t"] = ("Kapatınca Arkaplanda Çalışmaya Devam Et", "Keep Running in Background on Close", "Seguir en Segundo Plano al Cerrar"),
        ["sys_close_s"] = ("✕ tuşu uygulamayı kapatmaz, ~5 MB RAM ile tepsiye alır", "Closing hides to tray using ~5 MB RAM and 0% CPU", "Al cerrar se oculta en la bandeja con ~5 MB RAM y 0% CPU"),
        ["sys_restore_t"] = ("Çıkışta Orijinal Ekran Renklerini Geri Yükle", "Restore Original Display Colors on Exit", "Restaurar Colores Originales al Salir"),
        ["sys_restore_s"] = ("Uygulamadan tamamen çıkıldığında ekran varsayılana döner", "Cleanly reverts monitor colors when exiting the app", "Restaura los colores predeterminados al cerrar por completo"),
        ["sys_hotkeys_t"] = ("Global Oyun İçi Kısayollar", "Global In-Game Hotkeys", "Atajos Globales en Juego"),
        ["sys_hotkeys_s"] = ("Ctrl+Alt+V (Aç/Kapat) • Ctrl+Alt+P (Profil) • Ctrl+Alt+↑/↓ (Vibrance ±15%) • Ctrl+Alt+R (Sıfırla)", "Ctrl+Alt+V (Toggle) • Ctrl+Alt+P (Preset) • Ctrl+Alt+↑/↓ (Vibrance ±15%) • Ctrl+Alt+R (Reset)", "Ctrl+Alt+V (Activar) • Ctrl+Alt+P (Perfil) • Ctrl+Alt+↑/↓ (Vibrance ±15%) • Ctrl+Alt+R (Reiniciar)"),
        ["sys_lut_t"] = ("Oyunlarda Donanım LUT Koruması", "In-Game Hardware LUT Guard", "Protección de LUT en Juegos"),
        ["sys_lut_s"] = ("Tam ekran oyunlar gamayı sıfırlarsa profili otomatik yeniden uygular", "Re-applies gamma LUT if fullscreen games overwrite it", "Reaplica la curva LUT si un juego en pantalla completa la reinicia"),
        ["sec_diag"] = ("DONANIM & KAYNAK TANILAMA", "HARDWARE & RESOURCE DIAGNOSTICS", "DIAGNÓSTICO DE HARDWARE Y RECURSOS"),
        ["trim_mem"] = ("Belleği Temizle", "Trim Memory", "Liberar Memoria"),

        // Right Column Preview
        ["card_curve"] = ("TON EĞRİSİ (1D LUT)", "TONE CURVE (1D LUT)", "CURVA TONAL (LUT 1D)"),
        ["card_preview"] = ("CANLI ÖNİZLEME", "LIVE PREVIEW", "VISTA PREVIA"),
        ["card_engine"] = ("GRAFİK API MOTORU", "GRAPHICS API ENGINE", "MOTOR DE API GRÁFICA"),
        ["eng_matrix"] = ("DWM 5×5 GPU Matrisi", "DWM 5×5 GPU Matrix", "Matriz GPU DWM 5×5"),
        ["eng_lut"] = ("Donanım 16-bit LUT", "Hardware 16-bit LUT", "LUT Hardware 16-bit"),
        ["eng_game"] = ("Oyun Otomasyonu", "Game Auto-Switch", "Detección de Juegos"),
        ["eng_ddc"] = ("DDC/CI Arka Işık", "DDC/CI Backlight", "Retroiluminación DDC/CI"),
        ["ready"] = ("Hazır", "Ready", "Listo"),
        ["none"] = ("Yok", "None", "No"),
        ["off"] = ("Kapalı", "Off", "Inactivo"),
        ["games_count"] = ("oyun", "games", "juegos"),
        ["hold_compare"] = ("Basılı Tut: Orijinal Ekran", "Hold to Compare Original", "Mantén: Pantalla Original"),
        ["showing_original"] = ("Orijinal Ekran Gösteriliyor", "Showing Original Display", "Mostrando Pantalla Original"),
        ["double_click_hint"] = ("Çift tıklama herhangi bir ayarı sıfırlar", "Double-click any slider to reset", "Doble clic en cualquier barra para reiniciar"),

        // Tray Menu
        ["tray_open"] = ("OnyxColor'ı Aç", "Open OnyxColor", "Abrir OnyxColor"),
        ["tray_active"] = ("Renk Profili Aktif", "Color Profile Active", "Perfil de Color Activo"),
        ["tray_presets"] = ("Hızlı Profiller", "Quick Presets", "Perfiles Rápidos"),
        ["tray_reset"] = ("Varsayılana Sıfırla", "Reset to Default", "Restablecer"),
        ["tray_startup"] = ("Windows ile Başlat", "Start with Windows", "Iniciar con Windows"),
        ["tray_exit"] = ("Çıkış", "Exit", "Salir")
    };
}
