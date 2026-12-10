<div align="center">
  <img src="Assets/onyxcolor-logo.png" alt="OnyxColor Logo" width="84" />
  <h1>OnyxColor — Digital Vibrance (0–300%) y Motor de Color para Windows</h1>
  <p><strong>Alternativa moderna y de código abierto a VibranceGUI para NVIDIA, AMD e Intel con calibración de pantalla y perfiles por juego.</strong></p>
  <p>
    <a href="README.md">English</a> · <a href="README.tr.md">Türkçe</a> · <strong>Español</strong>
  </p>
  <p>
    Compatible con <strong>NVIDIA</strong>, <strong>AMD</strong> e <strong>Intel</strong> mediante APIs gráficas nativas de Windows.<br />
    Interfaz negra minimalista · Digital Vibrance 0–300% · Detección de Juegos · ~5 MB RAM · 0% CPU en reposo
  </p>

  <p>
    <a href="https://github.com/0x10e/OnyxColor/releases/latest">
      <img src="https://img.shields.io/github/v/release/0x10e/OnyxColor?style=flat-square&color=18181f&labelColor=09090c" alt="Última Versión" />
    </a>
    <img src="https://img.shields.io/badge/Plataforma-Windows%2010%20%2F%2011-18181f?style=flat-square&labelColor=09090c" alt="Windows 10/11" />
    <img src="https://img.shields.io/badge/GPU-NVIDIA%20%C2%B7%20AMD%20%C2%B7%20Intel-18181f?style=flat-square&labelColor=09090c" alt="Todas las GPU" />
    <img src="https://img.shields.io/badge/Idiomas-8%20Idiomas-18181f?style=flat-square&labelColor=09090c" alt="8 Idiomas" />
    <img src="https://img.shields.io/badge/Licencia-MIT-18181f?style=flat-square&labelColor=09090c" alt="Licencia MIT" />
  </p>

  <br />
  <img src="docs/images/onyxcolor-launch.gif" alt="Vista previa de OnyxColor" width="860" />
</div>

---

## ¿Por qué OnyxColor?

Los paneles de control de tarjetas gráficas limitan las funciones a una sola marca o requieren suites pesadas en segundo plano. **OnyxColor** utiliza directamente las APIs gráficas nativas de Windows para ofrecer calibración completa, **Digital Vibrance hasta 300%**, detección de juegos con iconos reales y control físico del monitor en cualquier PC.

- **Compatible con cualquier GPU** — Matriz de color GPU DWM 5×5 (`Magnification.dll`), LUT de hardware de 16 bits por monitor (`gdi32.dll`), DDC/CI (`dxva2.dll`) y DXGI (`dxgi.dll`).
- **Control total y restauración limpia** — Mientras está activo, anula las curvas LUT existentes del controlador GPU para evitar conflictos. Al desactivarlo o cerrarlo, restaura exactamente tus ajustes originales de GPU.
- **Consumo mínimo** — Al minimizarse a la bandeja libera recursos gráficos (**~5 MB de RAM**, **0.0% de CPU en reposo**).
- **8 Idiomas integrados** — Detecta automáticamente el idioma de Windows (**Español, English, Türkçe, Deutsch, Français, Português, Русский, 日本語**).

---

## Descarga e Inicio Rápido

1. Descarga **`OnyxColor.exe`** desde [**Última Versión (Releases)**](https://github.com/0x10e/OnyxColor/releases/latest).
2. Ejecuta `OnyxColor.exe` (requiere [.NET 8 Windows Desktop Runtime](https://dotnet.microsoft.com/en-us/download/dotnet/8.0)).
3. Al cerrar la ventana sigue funcionando en silencio en la bandeja del sistema. Clic izquierdo abre la interfaz; clic derecho abre el menú oscuro personalizado.

---

## Qué hace cada ajuste

### 1. Color y Digital Vibrance (Pestaña `Color`)
- **Digital Vibrance (`0% – 300%`):** Aumento de saturación preservando luminancia Rec.709 directamente en la GPU mediante DWM. `100%` es neutro, `200%` equivale al máximo de NVIDIA y `300%` ofrece saturación extendida para gaming sin alterar los tonos grises.
- **Brillo y Contraste:** Control limpio de luminosidad y contraste centrado en el punto medio.
- **Gamma Hardware (`0.40 – 2.80`):** Curva LUT de 16 bits y 256 puntos aplicada al monitor.
- **Temperatura Kelvin (`2500K – 10000K`), Matiz (Hue), Tinte y Filtro de Luz Azul.**
- **Aclarado Automático de Escenas Oscuras (Adaptativo):** Detector en tiempo real (activable/desactivable) que ilumina suavemente las zonas oscuras en la LUT de 16 bits al entrar en escenas oscuras y regresa a `0%` en escenas brillantes.
- **Aclarado Manual y Rango de Sombras:** Control directo de sombras sin quemar las altas luces.

### 2. RGB y Curva Tonal (Pestaña `RGB y Curva`)
- **Realce de Sombras (Black Equalizer):** Ilumina zonas oscuras en la LUT de 16 bits sin quemar las altas luces.
- **Contraste Curva-S Fílmica, Nivel de Negros y Blancos.**
- **Gamma, Ganancia y Desplazamiento por canal (R / G / B)** con gráfico en vivo.

### 3. Pestaña Dedicada de Detección de Juegos (`Juegos` — Iconos Oficiales)
- **`Detectar Juegos`:** Escanea **Steam**, **Epic Games** y **Riot Games** con iconos oficiales de alta resolución, o añade cualquiera con **`+ .exe`** o **`Activos`**.
- **Solo juegos instalados y Ubicación:** Detecta únicamente juegos instalados físicamente en disco con iconos oficiales y botón **`Abrir Ubicación`**.
- **Aplicar solo a la ventana del juego:** Aísla la saturación y el color únicamente a la ventana activa del juego para no alterar monitores secundarios.
- **Activo solo con juego abierto:** Mantiene el escritorio intacto y activa OnyxColor únicamente cuando uno de tus juegos configurados está en primer plano.
- **Sin perfiles forzados:** Ningún juego se modifica hasta que pulses **`Ajustar`** para crear su perfil propio.

### 4. Control Físico de Brillo y Contraste (DDC/CI), Copia y Restablecimiento
- Controla de forma limpia y segura únicamente el **Brillo de Retroiluminación** y el **Contraste de Hardware** del monitor seleccionado, sin alterar los registros internos de color del panel.
- Guarda automáticamente una copia permanente en `%LOCALAPPDATA%\OnyxColor\monitor-backups.json`, prepara los cambios hasta pulsar **`Guardar y Aplicar`**, y ofrece **`Restaurar Copia`** y **`Restablecer Fábrica`**.

### 5. Atajos Personalizables, Almacenamiento Local y Actualizaciones desde GitHub
- Guarda tus propios perfiles con **`+ Guardar`** y asígnales cualquier tecla o combinación (`Alt+1`, `Alt+2`, `F8`, etc.) para cambiar en vivo dentro del juego.
- Toda la configuración se organiza en `%LOCALAPPDATA%\OnyxColor` (`settings.json`, `games.json`, `profiles.json`, `monitor-backups.json`) con actualizaciones automáticas desde GitHub Releases al iniciar.

---

## Capturas de Pantalla

<table>
  <tr>
    <td width="50%"><img src="docs/images/screenshot-color.png" alt="Color y Detección de Juegos" /></td>
    <td width="50%"><img src="docs/images/screenshot-rgb.png" alt="RGB y Curva Tonal" /></td>
  </tr>
  <tr>
    <td width="50%"><img src="docs/images/screenshot-display.png" alt="Pantalla y Filtros" /></td>
    <td width="50%"><img src="docs/images/screenshot-settings.png" alt="Ajustes e Idiomas" /></td>
  </tr>
  <tr>
    <td width="50%"><img src="docs/images/screenshot-hotkeys.png" alt="Atajos Personalizables por Modo" /></td>
    <td width="50%" align="center"><img src="docs/images/screenshot-tray.png" alt="Menú Personalizado de Bandeja" width="250" /></td>
  </tr>
</table>

---

## Licencia

[Licencia MIT](LICENSE)
