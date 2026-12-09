# Arquitetura

```text
src/Clipa.Core     modelos e regras puras (sem UI/Win32), testados em tests/Clipa.Core.Tests
  Geometry/         PixelPoint, PixelRect (limites exclusivos), DisplayMonitor, DesktopTopology, DpiMath
  Selection/        SelectionMath (normalização, limitação, mover)
  Imaging/          PixelBuffer (bitmaps sintéticos para testes de recorte)
  Export/           CaptureFileNames (Clipa_yyyy-MM-dd_HH-mm-ss-fff, sem sobrescrita)
  Input/            HotkeyGesture
  Contracts/        IDisplayService, IHotkeyService
  Logging/          Log (fachada)
src/Clipa.Windows  Win32 / P/Invoke
  Display/          DisplayService (EnumDisplayMonitors, GetMonitorInfo, GetDpiForMonitor), WindowPlacement
  Capture/          GdiCaptureService (DIB + BitBlt, CAPTUREBLT, lacunas pretas, estatísticas)
  Hotkeys/          HotkeyService (RegisterHotKey em janela HWND_MESSAGE)
  Diagnostics/      SystemInfo (versão, DPI, cursor, opção Print Screen, outros capturadores)
src/Clipa.App      WinForms
  Program.cs        instância única (mutex Local\), modos de linha de comando
  TrayApplicationContext   bandeja, menu, atalhos, avisos
  Services/         CaptureCoordinator (estado/sessão única), ImageExport, DiagnosticsReport, FileLogger
  Overlay/          OverlaySession (estado único), OverlayWindow (uma por monitor), Annotations, ToolbarIcons
  Views/            DiagnosticsForm, AppIcon
```

## Fluxo de captura de região

1. Print Screen, Ctrl+Shift+F9 ou a bandeja chamam `CaptureCoordinator.RequestRegionCapture`. Uma trava de sessão única ignora pedidos repetidos.
2. `DwmFlush` garante que o menu da bandeja já saiu da tela. `DisplayService.GetTopology` fotografa os monitores.
3. `GdiCaptureService.Capture` congela o desktop virtual inteiro em um `Bitmap` 32bpp opaco.
4. `OverlaySession.Show` cria uma `OverlayWindow` por monitor, posicionada com `SetWindowPos` nos limites físicos exatos. Cada janela recebe a fatia normal e a escurecida da **mesma** imagem.
5. O mouse é convertido para coordenadas globais (`origem do monitor + local`). Durante o arrasto, a janela onde o clique começou captura o mouse, o que permite cruzar monitores. Todas as janelas desenham a mesma seleção global.
6. Copiar e salvar recortam o bitmap **original** e renderizam as anotações vetoriais por cima, na resolução física, em 24bpp.
7. `Ended` libera o frame e a trava. O log registra tempos por fase e contagem de objetos GDI/USER.

## Coordenadas

Tudo está em pixels físicos globais. O bitmap virtual tem origem no canto superior esquerdo de `VirtualBounds`, e `DesktopTopology.GlobalToBitmap`/`BitmapToGlobal` fazem a conversão. A UI não converte para DIPs: só dimensiona elementos pelo DPI do monitor onde eles ficam.
