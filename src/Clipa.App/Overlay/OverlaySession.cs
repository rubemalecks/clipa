using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Clipa.App.Services;
using Clipa.Core.Export;
using Clipa.Core.Geometry;
using Clipa.Core.Logging;
using Clipa.Core.Selection;
using Clipa.Windows.Capture;
using Clipa.Windows.Diagnostics;

namespace Clipa.App.Overlay
{
    internal enum OverlayTool
    {
        None,
        Pen,
        Line,
        Arrow,
        Rectangle,
        Ellipse,
        Marker,
        Text,
        Number,
        Redact
    }

    internal enum SessionEndKind
    {
        Cancelled,
        Copied,
        Saved,
        /// <summary>"Copiar texto": o recorte (sem anotações) vai para o OCR.</summary>
        TextRequested
    }

    internal sealed class SessionEndedEventArgs : EventArgs
    {
        public SessionEndedEventArgs(SessionEndKind kind, string filePath, int width, int height)
        {
            Kind = kind;
            FilePath = filePath;
            Width = width;
            Height = height;
        }

        public SessionEndKind Kind { get; private set; }
        public string FilePath { get; private set; }
        public int Width { get; private set; }
        public int Height { get; private set; }
        /// <summary>Somente em TextRequested: recorte original; o receptor passa a ser dono.</summary>
        public Bitmap Image { get; set; }
    }

    /// <summary>
    /// Sessão de seleção/edição sobre a imagem congelada. Único dono do estado: seleção em pixels
    /// físicos globais, ferramentas, anotações e desfazer/refazer. Cria uma janela por monitor e
    /// todas desenham a mesma seleção global. A exportação recorta o bitmap ORIGINAL.
    /// </summary>
    internal sealed class OverlaySession
    {
        private enum DragKind { None, NewSelection, Move, Resize, Draw }

        private enum Handle { None, TopLeft, Top, TopRight, Right, BottomRight, Bottom, BottomLeft, Left }

        private sealed class ToolbarButton
        {
            public ButtonId Id;
            public PixelRect Rect;
            public string Tooltip;
            public Color PaletteColor;
            public int Dpi;
        }

        internal static readonly Color[] Palette =
        {
            Color.FromArgb(0xE5, 0x39, 0x35), Color.FromArgb(0xFB, 0x8C, 0x00), Color.FromArgb(0xFD, 0xD8, 0x35),
            Color.FromArgb(0x43, 0xA0, 0x47), Color.FromArgb(0x1E, 0x88, 0xE5), Color.FromArgb(0x8E, 0x24, 0xAA),
            Color.Black, Color.White
        };

        private static readonly Color Accent = Color.FromArgb(0x15, 0x65, 0xC0);
        private static string _lastSaveFolder;
        private static Color _lastColor = Palette[0];
        private static int _lastStroke = 3;

        private readonly CapturedFrame _frame;
        private readonly DesktopTopology _topology;
        private readonly List<OverlayWindow> _windows = new List<OverlayWindow>();
        private readonly List<Annotation> _annotations = new List<Annotation>();
        private readonly List<Annotation> _redo = new List<Annotation>();
        private readonly List<ToolbarButton> _buttons = new List<ToolbarButton>();
        private PixelRect _toolPanel = PixelRect.Empty;
        private PixelRect _actionPanel = PixelRect.Empty;
        private PixelRect _palettePanel = PixelRect.Empty;

        private PixelRect _selection = PixelRect.Empty;
        private bool _hasSelection;
        private DragKind _drag = DragKind.None;
        private Handle _resizeHandle = Handle.None;
        private PixelPoint _dragStart;
        private PixelRect _dragOriginal;
        private OverlayWindow _dragWindow;

        private OverlayTool _tool = OverlayTool.None;
        private Color _color = _lastColor;
        private int _stroke = _lastStroke;
        private Annotation _current;
        private TextAnnotation _editingText;
        private bool _paletteOpen;
        private PixelPoint _mouse;
        private ToolbarButton _hover;
        private bool _ended;
        private bool _hidden;
        private System.Threading.SynchronizationContext _ui;

        public OverlaySession(CapturedFrame frame)
        {
            if (frame == null) throw new ArgumentNullException("frame");
            _frame = frame;
            _topology = frame.Topology;
        }

        public event EventHandler<SessionEndedEventArgs> Ended;

        public bool IsActive
        {
            get { return !_ended; }
        }

        // ------------------------------------------------------------------ ciclo de vida

        public void Show()
        {
            _ui = System.Threading.SynchronizationContext.Current;
            PixelPoint cursor, logical;
            if (!SystemInfo.TryGetCursor(out cursor, out logical)) cursor = _topology.VirtualBounds.TopLeft;
            _mouse = cursor;
            DisplayMonitor active = _topology.MonitorAt(cursor) ?? _topology.Primary ?? _topology.Monitors[0];

            foreach (var m in _topology.Monitors) _windows.Add(OverlayWindow.Create(this, m, _frame.Image, _topology));

            // Abre primeiro as janelas sem ativação e por último a do monitor sob o cursor, que
            // recebe o foco de teclado (Esc, Ctrl+C...).
            foreach (var w in _windows.Where(x => x.Monitor != active)) w.ShowOverlay(false);
            _windows.First(x => x.Monitor == active).ShowOverlay(true);
            Log.Info("[overlay] {0} janela(s) abertas; foco no monitor {1}", _windows.Count, active.Index);
        }

        public void Cancel()
        {
            End(SessionEndKind.Cancelled, null, 0, 0);
        }

        private void End(SessionEndKind kind, string path, int width, int height)
        {
            if (_ended) return;
            _ended = true;
            _lastColor = _color;
            _lastStroke = _stroke;
            Log.Info("[seleção] sessão encerrada: {0}", kind);

            // Esconde já; fecha/libera depois que o evento de entrada atual terminar, para não
            // destruir a janela dentro do próprio handler de mouse/teclado.
            var windows = _windows.ToList();
            _windows.Clear();
            foreach (var w in windows)
            {
                try { w.Hide(); } catch (Exception ex) { Log.Error(ex, "[overlay] falha ao esconder janela"); }
            }

            var args = new SessionEndedEventArgs(kind, path, width, height) { Image = _endImage };
            _endImage = null;
            Action finish = () =>
            {
                foreach (var w in windows)
                {
                    try
                    {
                        w.CloseBySession();
                        w.Dispose();
                    }
                    catch (Exception ex)
                    {
                        Log.Error(ex, "[overlay] falha ao fechar janela");
                    }
                }
                var handler = Ended;
                if (handler != null) handler(this, args);
            };
            if (_ui != null) _ui.Post(_ => finish(), null);
            else finish();
        }

        private void HideWindows()
        {
            _hidden = true;
            foreach (var w in _windows) w.Hide();
        }

        private void RestoreWindows()
        {
            _hidden = false;
            OverlayWindow focus = _windows.FirstOrDefault(w => w.Monitor.Bounds.Contains(_selection.TopLeft)) ?? _windows[0];
            foreach (var w in _windows.Where(x => x != focus)) w.ShowOverlay(false);
            focus.ShowOverlay(true);
        }

        private void InvalidateAll()
        {
            if (_hidden) return;
            foreach (var w in _windows) w.Invalidate();
        }

        private void Guard(Action action)
        {
            if (_ended) return;
            try
            {
                action();
            }
            catch (Exception ex)
            {
                Log.Error(ex, "[seleção] erro inesperado; sessão cancelada para não bloquear a tela");
                Cancel();
            }
        }

        // ------------------------------------------------------------------ entrada de mouse

        public void OnMouseDown(OverlayWindow window, MouseButtons button, PixelPoint p, int clicks)
        {
            Guard(() => MouseDown(window, button, p, clicks));
        }

        public void OnMouseMove(OverlayWindow window, PixelPoint p)
        {
            Guard(() => MouseMove(window, p));
        }

        public void OnMouseUp(OverlayWindow window, MouseButtons button, PixelPoint p)
        {
            Guard(() => FinishDrag(p));
        }

        public void OnCaptureLost(OverlayWindow window)
        {
            Guard(() =>
            {
                if (_drag != DragKind.None && window == _dragWindow) FinishDrag(_mouse);
            });
        }

        public void OnMouseWheel(int delta)
        {
            Guard(() =>
            {
                if (!_hasSelection) return;
                _stroke = Math.Max(1, Math.Min(40, _stroke + (delta > 0 ? 1 : -1)));
                if (_editingText != null) _editingText.Stroke = _stroke;
                InvalidateAll();
            });
        }

        private void MouseDown(OverlayWindow window, MouseButtons button, PixelPoint p, int clicks)
        {
            _mouse = p;
            if (button == MouseButtons.Right)
            {
                Cancel();
                return;
            }
            if (button != MouseButtons.Left) return;

            ToolbarButton hit = HitButton(p);
            if (hit != null)
            {
                Execute(hit);
                return;
            }

            if (_paletteOpen)
            {
                _paletteOpen = false;
                LayoutToolbars();
            }

            bool hadText = _editingText != null;
            CommitText();

            if (!_hasSelection)
            {
                if (SelectionMath.CanStartSelection(_topology, p)) BeginDrag(window, DragKind.NewSelection, p);
                return;
            }

            Handle handle = HitHandle(p);
            if (handle != Handle.None)
            {
                _resizeHandle = handle;
                BeginDrag(window, DragKind.Resize, p);
                return;
            }

            bool inside = _selection.Contains(p);
            if (_tool != OverlayTool.None)
            {
                if (!inside) return;
                var pt = new Point(p.X, p.Y);
                switch (_tool)
                {
                    case OverlayTool.Text:
                        if (!hadText) _editingText = new TextAnnotation(_color, _stroke, pt);
                        InvalidateAll();
                        return;
                    case OverlayTool.Number:
                        int n = _annotations.OfType<NumberAnnotation>().Count() + 1;
                        AddAnnotation(new NumberAnnotation(_color, _stroke, pt, n));
                        return;
                    case OverlayTool.Pen:
                        _current = new FreehandAnnotation(_color, _stroke, pt, false);
                        break;
                    case OverlayTool.Marker:
                        _current = new FreehandAnnotation(_color, _stroke, pt, true);
                        break;
                    case OverlayTool.Line:
                        _current = new ShapeAnnotation(ShapeKind.Line, _color, _stroke, pt);
                        break;
                    case OverlayTool.Arrow:
                        _current = new ShapeAnnotation(ShapeKind.Arrow, _color, _stroke, pt);
                        break;
                    case OverlayTool.Rectangle:
                        _current = new ShapeAnnotation(ShapeKind.Rectangle, _color, _stroke, pt);
                        break;
                    case OverlayTool.Ellipse:
                        _current = new ShapeAnnotation(ShapeKind.Ellipse, _color, _stroke, pt);
                        break;
                    case OverlayTool.Redact:
                        _current = new ShapeAnnotation(ShapeKind.Redact, _color, _stroke, pt);
                        break;
                }
                BeginDrag(window, DragKind.Draw, p);
                return;
            }

            if (inside)
            {
                if (clicks >= 2)
                {
                    Copy();
                    return;
                }
                BeginDrag(window, DragKind.Move, p);
            }
            else if (SelectionMath.CanStartSelection(_topology, p))
            {
                BeginDrag(window, DragKind.NewSelection, p);
            }
        }

        private void BeginDrag(OverlayWindow window, DragKind kind, PixelPoint p)
        {
            _drag = kind;
            _dragStart = p;
            _dragOriginal = _selection;
            _dragWindow = window;
            window.Capture = true;
            if (kind == DragKind.NewSelection)
            {
                _selection = PixelRect.FromPoints(p, p);
                Log.Info("[seleção] iniciada em {0} (monitor {1})", p, _topology.MonitorAt(p).Index);
            }
            InvalidateAll();
        }

        private void MouseMove(OverlayWindow window, PixelPoint p)
        {
            _mouse = p;
            PixelRect bounds = _topology.VirtualBounds;
            switch (_drag)
            {
                case DragKind.NewSelection:
                    _selection = SelectionMath.FromDrag(_dragStart, p, bounds);
                    InvalidateAll();
                    return;
                case DragKind.Move:
                    _selection = SelectionMath.MoveWithin(_dragOriginal, p.X - _dragStart.X, p.Y - _dragStart.Y, bounds);
                    InvalidateAll();
                    return;
                case DragKind.Resize:
                    _selection = Resize(_dragOriginal, _resizeHandle, p.X - _dragStart.X, p.Y - _dragStart.Y).Intersect(bounds);
                    InvalidateAll();
                    return;
                case DragKind.Draw:
                    if (_current != null) _current.Update(new Point(p.X, p.Y));
                    InvalidateAll();
                    return;
            }

            ToolbarButton hover = HitButton(p);
            if (hover != _hover)
            {
                _hover = hover;
                InvalidateAll();
            }
            else if (!_hasSelection)
            {
                InvalidateAll(); // atualiza a mira/coordenadas antes de selecionar
            }
            window.Cursor = CursorFor(p);
        }

        private void FinishDrag(PixelPoint p)
        {
            if (_drag == DragKind.None) return;
            DragKind kind = _drag;
            _drag = DragKind.None;
            if (_dragWindow != null && _dragWindow.Capture) _dragWindow.Capture = false;
            _dragWindow = null;

            switch (kind)
            {
                case DragKind.NewSelection:
                    if (_selection.IsEmpty)
                    {
                        _selection = _dragOriginal;
                    }
                    else
                    {
                        _hasSelection = true;
                        Log.Info("[seleção] finalizada: {0}", _selection);
                    }
                    break;
                case DragKind.Resize:
                    if (_selection.IsEmpty) _selection = _dragOriginal;
                    break;
                case DragKind.Draw:
                    if (_current != null && _current.IsMeaningful) AddAnnotation(_current);
                    _current = null;
                    break;
            }
            LayoutToolbars();
            InvalidateAll();
        }

        private static PixelRect Resize(PixelRect r, Handle h, int dx, int dy)
        {
            int l = r.Left, t = r.Top, rr = r.Right, b = r.Bottom;
            if (h == Handle.TopLeft || h == Handle.Left || h == Handle.BottomLeft) l += dx;
            if (h == Handle.TopRight || h == Handle.Right || h == Handle.BottomRight) rr += dx;
            if (h == Handle.TopLeft || h == Handle.Top || h == Handle.TopRight) t += dy;
            if (h == Handle.BottomLeft || h == Handle.Bottom || h == Handle.BottomRight) b += dy;
            return PixelRect.FromPoints(new PixelPoint(l, t), new PixelPoint(rr, b));
        }

        // ------------------------------------------------------------------ teclado

        public bool HandleKey(Keys keyData)
        {
            if (_ended) return false;
            bool handled = false;
            Guard(() => handled = Key(keyData));
            return handled;
        }

        private bool Key(Keys keyData)
        {
            Keys key = keyData & Keys.KeyCode;
            bool ctrl = (keyData & Keys.Control) != 0;
            bool shift = (keyData & Keys.Shift) != 0;

            if (keyData == (Keys.Alt | Keys.F4))
            {
                Cancel();
                return true;
            }

            if (_editingText != null && !ctrl)
            {
                switch (key)
                {
                    case Keys.Escape:
                        CommitText();
                        return true;
                    case Keys.Enter:
                        _editingText.Append('\n');
                        InvalidateAll();
                        return true;
                    case Keys.Back:
                        _editingText.Backspace();
                        InvalidateAll();
                        return true;
                }
                return false; // caracteres chegam por HandleChar
            }

            if (key == Keys.Escape)
            {
                if (_paletteOpen)
                {
                    _paletteOpen = false;
                    LayoutToolbars();
                    InvalidateAll();
                }
                else
                {
                    Cancel();
                }
                return true;
            }

            if (ctrl && key == Keys.C) { Copy(); return true; }
            if (ctrl && key == Keys.S) { SaveAs(); return true; }
            if (ctrl && key == Keys.T) { CopyText(); return true; }
            if (ctrl && key == Keys.Z && !shift) { Undo(); return true; }
            if (ctrl && (key == Keys.Y || (key == Keys.Z && shift))) { Redo(); return true; }
            if (key == Keys.Enter && !ctrl) { Copy(); return true; }

            if (_hasSelection && _drag == DragKind.None &&
                (key == Keys.Left || key == Keys.Right || key == Keys.Up || key == Keys.Down))
            {
                int step = shift ? 10 : 1;
                int dx = key == Keys.Left ? -step : key == Keys.Right ? step : 0;
                int dy = key == Keys.Up ? -step : key == Keys.Down ? step : 0;
                _selection = SelectionMath.MoveWithin(_selection, dx, dy, _topology.VirtualBounds);
                LayoutToolbars();
                InvalidateAll();
                return true;
            }
            return false;
        }

        public bool HandleChar(char c)
        {
            if (_ended || _editingText == null) return false;
            if (c < ' ') return false;
            _editingText.Append(c);
            InvalidateAll();
            return true;
        }

        // ------------------------------------------------------------------ ações

        private void Execute(ToolbarButton b)
        {
            switch (b.Id)
            {
                case ButtonId.ToolPen: SelectTool(OverlayTool.Pen); break;
                case ButtonId.ToolLine: SelectTool(OverlayTool.Line); break;
                case ButtonId.ToolArrow: SelectTool(OverlayTool.Arrow); break;
                case ButtonId.ToolRectangle: SelectTool(OverlayTool.Rectangle); break;
                case ButtonId.ToolEllipse: SelectTool(OverlayTool.Ellipse); break;
                case ButtonId.ToolMarker: SelectTool(OverlayTool.Marker); break;
                case ButtonId.ToolText: SelectTool(OverlayTool.Text); break;
                case ButtonId.ToolNumber: SelectTool(OverlayTool.Number); break;
                case ButtonId.ToolRedact: SelectTool(OverlayTool.Redact); break;
                case ButtonId.Color:
                    _paletteOpen = !_paletteOpen;
                    LayoutToolbars();
                    break;
                case ButtonId.Palette:
                    _color = b.PaletteColor;
                    if (_editingText != null) _editingText.Color = _color;
                    _paletteOpen = false;
                    LayoutToolbars();
                    break;
                case ButtonId.Undo: Undo(); break;
                case ButtonId.Redo: Redo(); break;
                case ButtonId.Copy: Copy(); return;
                case ButtonId.CopyText: CopyText(); return;
                case ButtonId.Save: SaveAs(); return;
                case ButtonId.Close: Cancel(); return;
            }
            InvalidateAll();
        }

        private void SelectTool(OverlayTool tool)
        {
            CommitText();
            _tool = _tool == tool ? OverlayTool.None : tool;
        }

        private void AddAnnotation(Annotation a)
        {
            _annotations.Add(a);
            _redo.Clear();
            InvalidateAll();
        }

        private void CommitText()
        {
            if (_editingText == null) return;
            TextAnnotation t = _editingText;
            _editingText = null;
            if (t.IsMeaningful) AddAnnotation(t);
            InvalidateAll();
        }

        private void Undo()
        {
            if (_editingText != null)
            {
                _editingText = null;
                InvalidateAll();
                return;
            }
            if (_annotations.Count == 0) return;
            _redo.Add(_annotations[_annotations.Count - 1]);
            _annotations.RemoveAt(_annotations.Count - 1);
            InvalidateAll();
        }

        private void Redo()
        {
            if (_redo.Count == 0) return;
            _annotations.Add(_redo[_redo.Count - 1]);
            _redo.RemoveAt(_redo.Count - 1);
            InvalidateAll();
        }

        private void Copy()
        {
            CommitText();
            if (!_hasSelection || _selection.IsEmpty) return;
            using (Bitmap result = RenderResult())
            {
                HideWindows();
                string error = ImageExport.TrySetClipboard(result);
                if (error == null)
                {
                    End(SessionEndKind.Copied, null, result.Width, result.Height);
                    return;
                }
                MessageBox.Show(error, "Clipa", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                RestoreWindows();
            }
        }

        private Bitmap _endImage;

        /// <summary>Extrai o texto do recorte ORIGINAL (sem anotações) com o OCR do Windows.</summary>
        private void CopyText()
        {
            CommitText();
            if (!_hasSelection || _selection.IsEmpty) return;
            _endImage = RenderCrop(false);
            End(SessionEndKind.TextRequested, null, _selection.Width, _selection.Height);
        }

        private void SaveAs()
        {
            CommitText();
            if (!_hasSelection || _selection.IsEmpty) return;
            using (Bitmap result = RenderResult())
            {
                HideWindows();
                string folder = _lastSaveFolder;
                if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
                {
                    folder = AppPaths.CapturesDirectory;
                    try { Directory.CreateDirectory(folder); } catch (Exception) { folder = null; }
                }

                string path = null;
                using (var owner = CreateDialogOwner())
                using (var dlg = new SaveFileDialog())
                {
                    dlg.Title = "Salvar captura";
                    dlg.Filter = "Imagem PNG (*.png)|*.png|Imagem JPEG (*.jpg)|*.jpg";
                    dlg.FileName = CaptureFileNames.BuildBaseName(DateTime.Now) + ".png";
                    dlg.AddExtension = true;
                    dlg.OverwritePrompt = true;
                    if (folder != null) dlg.InitialDirectory = folder;
                    if (dlg.ShowDialog(owner) == DialogResult.OK) path = dlg.FileName;
                }

                if (path == null)
                {
                    Log.Info("[exportação] salvar cancelado; sessão restaurada");
                    RestoreWindows();
                    return;
                }

                try
                {
                    ImageExport.SaveToFile(result, path);
                    _lastSaveFolder = Path.GetDirectoryName(path);
                    End(SessionEndKind.Saved, path, result.Width, result.Height);
                }
                catch (Exception ex)
                {
                    Log.Error(ex, "[exportação] falha ao salvar {0}", path);
                    MessageBox.Show("Não foi possível salvar o arquivo:\n" + path + "\n\n" + ex.Message +
                                    "\n\nEscolha outra pasta e tente novamente.", "Clipa", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    RestoreWindows();
                }
            }
        }

        private Form CreateDialogOwner()
        {
            DisplayMonitor m = _topology.MonitorAt(_selection.TopLeft) ?? _topology.Primary ?? _topology.Monitors[0];
            var owner = new Form
            {
                FormBorderStyle = FormBorderStyle.None,
                ShowInTaskbar = false,
                TopMost = true,
                StartPosition = FormStartPosition.Manual,
                Opacity = 0,
                Bounds = new Rectangle(m.WorkArea.Left + m.WorkArea.Width / 2, m.WorkArea.Top + m.WorkArea.Height / 3, 1, 1)
            };
            owner.Show();
            owner.Activate();
            return owner;
        }

        /// <summary>Recorte do bitmap original + anotações, opaco (24 bpp), na resolução física.</summary>
        private Bitmap RenderResult()
        {
            return RenderCrop(true);
        }

        /// <summary>Somente testes de qualidade: recorte sem anotações de uma seleção.</summary>
        internal Bitmap SelfTestCrop(PixelRect selection)
        {
            _selection = selection;
            _hasSelection = true;
            return RenderCrop(false);
        }

        private Bitmap RenderCrop(bool withAnnotations)
        {
            PixelRect sel = _selection;
            PixelRect src = _topology.GlobalToBitmap(sel);
            var result = new Bitmap(sel.Width, sel.Height, PixelFormat.Format24bppRgb);
            using (Graphics g = Graphics.FromImage(result))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(_frame.Image, new Rectangle(0, 0, sel.Width, sel.Height),
                    new Rectangle(src.Left, src.Top, src.Width, src.Height), GraphicsUnit.Pixel);

                g.CompositingMode = CompositingMode.SourceOver;
                g.PixelOffsetMode = PixelOffsetMode.Default;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.TranslateTransform(-sel.Left, -sel.Top);
                if (withAnnotations) foreach (var a in _annotations) a.Render(g);
            }
            Log.Info("[exportação] recorte {0} com {1} anotação(ões)", sel, withAnnotations ? _annotations.Count : 0);
            return result;
        }

        /// <summary>
        /// Somente para a documentação: desenha, fora da tela, a visão das sobreposições de todos os
        /// monitores (escurecimento, seleção, anotações e barras) num bitmap do desktop virtual.
        /// </summary>
        internal Bitmap DemoRender(PixelRect selection, IEnumerable<Annotation> annotations, OverlayTool tool)
        {
            _selection = selection.Intersect(_topology.VirtualBounds);
            _hasSelection = true;
            _tool = tool;
            _annotations.AddRange(annotations);
            LayoutToolbars();
            PixelRect vb = _topology.VirtualBounds;
            var canvas = new Bitmap(vb.Width, vb.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(canvas))
            {
                g.Clear(Color.Black);
                foreach (DisplayMonitor m in _topology.Monitors)
                {
                    using (OverlayWindow w = OverlayWindow.Create(this, m, _frame.Image, _topology))
                    {
                        GraphicsState state = g.Save();
                        g.TranslateTransform(m.Bounds.Left - vb.Left, m.Bounds.Top - vb.Top);
                        g.SetClip(new Rectangle(0, 0, m.Bounds.Width, m.Bounds.Height));
                        PaintCore(g, w);
                        g.Restore(state);
                    }
                }
            }
            return canvas;
        }

        /// <summary>Somente para a documentação: a imagem final (recorte + anotações).</summary>
        internal Bitmap DemoResult()
        {
            return RenderResult();
        }

        /// <summary>
        /// Autoteste (--selftest-overlay): aplica uma seleção e anotações programaticamente e
        /// devolve a imagem exportada, sem tocar no clipboard.
        /// </summary>
        internal Bitmap SelfTestRender(PixelRect selection)
        {
            _selection = selection.Intersect(_topology.VirtualBounds);
            _hasSelection = true;
            var c = new Point(_selection.Left + _selection.Width / 2, _selection.Top + _selection.Height / 2);
            var arrow = new ShapeAnnotation(ShapeKind.Arrow, Palette[0], 4, new Point(_selection.Left + 10, _selection.Top + 10));
            arrow.Update(c);
            _annotations.Add(arrow);
            var rect = new ShapeAnnotation(ShapeKind.Rectangle, Palette[4], 3, new Point(c.X + 10, c.Y + 10));
            rect.Update(new Point(_selection.Right - 10, _selection.Bottom - 10));
            _annotations.Add(rect);
            _annotations.Add(new NumberAnnotation(Palette[3], 3, new Point(_selection.Left + 40, _selection.Bottom - 40), 1));
            var text = new TextAnnotation(Palette[0], 3, new Point(_selection.Left + 60, _selection.Top + 20));
            foreach (char ch in "Clipa teste") text.Append(ch);
            _annotations.Add(text);
            LayoutToolbars();
            InvalidateAll();
            return RenderResult();
        }

        // ------------------------------------------------------------------ layout e hit-test

        private static int Dip(double dip, int dpi)
        {
            return DpiMath.DipToPhysical(dip, dpi > 0 ? dpi : DpiMath.DefaultDpi);
        }

        private int DpiAt(PixelPoint p)
        {
            DisplayMonitor m = _topology.MonitorAt(p) ?? _topology.Primary ?? _topology.Monitors[0];
            return m.Dpi > 0 ? m.Dpi : DpiMath.DefaultDpi;
        }

        private DisplayMonitor ToolbarMonitor()
        {
            return _topology.MonitorAt(new PixelPoint(_selection.Right - 1, _selection.Bottom - 1))
                   ?? _topology.MonitorAt(new PixelPoint(_selection.Left + _selection.Width / 2, _selection.Top + _selection.Height / 2))
                   ?? _topology.MonitorAt(_selection.TopLeft)
                   ?? _topology.Primary ?? _topology.Monitors[0];
        }

        private void LayoutToolbars()
        {
            _buttons.Clear();
            _hover = null;
            _toolPanel = _actionPanel = _palettePanel = PixelRect.Empty;
            if (!_hasSelection || _selection.IsEmpty) return;

            DisplayMonitor m = ToolbarMonitor();
            PixelRect mb = m.Bounds;
            int dpi = m.Dpi > 0 ? m.Dpi : DpiMath.DefaultDpi;
            int s = Dip(32, dpi), gap = Dip(6, dpi), pad = Dip(4, dpi);

            // Coluna de ferramentas: à direita da seleção, ou à esquerda, ou por dentro.
            var tools = new[]
            {
                Tuple.Create(ButtonId.ToolPen, "Lápis"), Tuple.Create(ButtonId.ToolLine, "Linha"),
                Tuple.Create(ButtonId.ToolArrow, "Seta"), Tuple.Create(ButtonId.ToolRectangle, "Retângulo"),
                Tuple.Create(ButtonId.ToolEllipse, "Elipse"), Tuple.Create(ButtonId.ToolMarker, "Marcador"),
                Tuple.Create(ButtonId.ToolText, "Texto (Enter = nova linha, Esc = concluir)"),
                Tuple.Create(ButtonId.ToolNumber, "Numeração"), Tuple.Create(ButtonId.ToolRedact, "Ocultar (retângulo sólido)"),
                Tuple.Create(ButtonId.Color, "Cor (roda do mouse = espessura)")
            };
            int colW = s + pad * 2, colH = tools.Length * s + pad * 2;
            int x = _selection.Right + gap;
            if (x + colW > mb.Right) x = _selection.Left - gap - colW;
            if (x < mb.Left) x = _selection.Right - colW - gap;
            x = Clamp(x, mb.Left, mb.Right - colW);
            int y = Clamp(_selection.Bottom - colH, mb.Top, mb.Bottom - colH);
            _toolPanel = PixelRect.FromXYWH(x, y, colW, colH);
            for (int i = 0; i < tools.Length; i++)
                AddButton(tools[i].Item1, tools[i].Item2, PixelRect.FromXYWH(x + pad, y + pad + i * s, s, s), dpi, Color.Empty);

            // Barra de ações: abaixo da seleção (alinhada à direita), ou acima, ou por dentro.
            var actions = new[]
            {
                Tuple.Create(ButtonId.Undo, "Desfazer (Ctrl+Z)"), Tuple.Create(ButtonId.Redo, "Refazer (Ctrl+Y)"),
                Tuple.Create(ButtonId.Copy, "Copiar (Ctrl+C / Enter)"), Tuple.Create(ButtonId.CopyText, "Copiar texto da imagem (Ctrl+T)"), Tuple.Create(ButtonId.Save, "Salvar (Ctrl+S)"),
                Tuple.Create(ButtonId.Close, "Fechar (Esc)")
            };
            int rowW = actions.Length * s + pad * 2, rowH = s + pad * 2;
            int ay = _selection.Bottom + gap;
            if (ay + rowH > mb.Bottom) ay = _selection.Top - gap - rowH;
            if (ay < mb.Top) ay = _selection.Bottom - rowH - gap;
            ay = Clamp(ay, mb.Top, mb.Bottom - rowH);
            int ax = _selection.Right - rowW;
            if (_toolPanel.IntersectsWith(PixelRect.FromXYWH(ax, ay, rowW, rowH))) ax = _toolPanel.Left - gap - rowW;
            ax = Clamp(ax, mb.Left, mb.Right - rowW);
            _actionPanel = PixelRect.FromXYWH(ax, ay, rowW, rowH);
            for (int i = 0; i < actions.Length; i++)
                AddButton(actions[i].Item1, actions[i].Item2, PixelRect.FromXYWH(ax + pad + i * s, ay + pad, s, s), dpi, Color.Empty);

            if (_paletteOpen)
            {
                ToolbarButton colorBtn = _buttons.First(b => b.Id == ButtonId.Color);
                int pw = Palette.Length * s + pad * 2, ph = s + pad * 2;
                int px = colorBtn.Rect.Left - pad - gap - pw;
                if (px < mb.Left) px = _toolPanel.Right + gap;
                px = Clamp(px, mb.Left, mb.Right - pw);
                int py = Clamp(colorBtn.Rect.Top - pad, mb.Top, mb.Bottom - ph);
                _palettePanel = PixelRect.FromXYWH(px, py, pw, ph);
                for (int i = 0; i < Palette.Length; i++)
                    AddButton(ButtonId.Palette, ColorName(i), PixelRect.FromXYWH(px + pad + i * s, py + pad, s, s), dpi, Palette[i]);
            }
        }

        private static string ColorName(int i)
        {
            string[] names = { "Vermelho", "Laranja", "Amarelo", "Verde", "Azul", "Roxo", "Preto", "Branco" };
            return names[i];
        }

        private void AddButton(ButtonId id, string tooltip, PixelRect rect, int dpi, Color paletteColor)
        {
            _buttons.Add(new ToolbarButton { Id = id, Tooltip = tooltip, Rect = rect, Dpi = dpi, PaletteColor = paletteColor });
        }

        private static int Clamp(int v, int min, int max)
        {
            if (max < min) return min;
            return Math.Max(min, Math.Min(max, v));
        }

        private ToolbarButton HitButton(PixelPoint p)
        {
            if (_drag != DragKind.None) return null;
            // A paleta fica por cima; percorre do fim para o início.
            for (int i = _buttons.Count - 1; i >= 0; i--)
                if (_buttons[i].Rect.Contains(p)) return _buttons[i];
            return null;
        }

        private IEnumerable<KeyValuePair<Handle, PixelPoint>> HandlePoints()
        {
            PixelRect r = _selection;
            int cx = r.Left + r.Width / 2, cy = r.Top + r.Height / 2;
            yield return new KeyValuePair<Handle, PixelPoint>(Handle.TopLeft, new PixelPoint(r.Left, r.Top));
            yield return new KeyValuePair<Handle, PixelPoint>(Handle.Top, new PixelPoint(cx, r.Top));
            yield return new KeyValuePair<Handle, PixelPoint>(Handle.TopRight, new PixelPoint(r.Right, r.Top));
            yield return new KeyValuePair<Handle, PixelPoint>(Handle.Right, new PixelPoint(r.Right, cy));
            yield return new KeyValuePair<Handle, PixelPoint>(Handle.BottomRight, new PixelPoint(r.Right, r.Bottom));
            yield return new KeyValuePair<Handle, PixelPoint>(Handle.Bottom, new PixelPoint(cx, r.Bottom));
            yield return new KeyValuePair<Handle, PixelPoint>(Handle.BottomLeft, new PixelPoint(r.Left, r.Bottom));
            yield return new KeyValuePair<Handle, PixelPoint>(Handle.Left, new PixelPoint(r.Left, cy));
        }

        private Handle HitHandle(PixelPoint p)
        {
            if (!_hasSelection) return Handle.None;
            foreach (var h in HandlePoints())
            {
                int tol = Dip(7, DpiAt(h.Value));
                if (Math.Abs(p.X - h.Value.X) <= tol && Math.Abs(p.Y - h.Value.Y) <= tol) return h.Key;
            }
            return Handle.None;
        }

        private Cursor CursorFor(PixelPoint p)
        {
            if (HitButton(p) != null) return Cursors.Hand;
            if (!_hasSelection) return Cursors.Cross;
            switch (HitHandle(p))
            {
                case Handle.TopLeft:
                case Handle.BottomRight:
                    return Cursors.SizeNWSE;
                case Handle.TopRight:
                case Handle.BottomLeft:
                    return Cursors.SizeNESW;
                case Handle.Top:
                case Handle.Bottom:
                    return Cursors.SizeNS;
                case Handle.Left:
                case Handle.Right:
                    return Cursors.SizeWE;
            }
            bool inside = _selection.Contains(p);
            if (_tool == OverlayTool.None) return inside ? Cursors.SizeAll : Cursors.Cross;
            if (!inside) return Cursors.Default;
            return _tool == OverlayTool.Text ? Cursors.IBeam : Cursors.Cross;
        }

        // ------------------------------------------------------------------ pintura

        public void Paint(Graphics g, OverlayWindow w)
        {
            if (_ended) return;
            try
            {
                PaintCore(g, w);
            }
            catch (Exception ex)
            {
                Log.Error(ex, "[overlay] erro ao desenhar; sessão cancelada");
                w.BeginInvoke(new Action(Cancel));
            }
        }

        private void PaintCore(Graphics g, OverlayWindow w)
        {
            PixelRect mb = w.Monitor.Bounds;
            var full = new Rectangle(0, 0, mb.Width, mb.Height);

            g.CompositingMode = CompositingMode.SourceCopy;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.DrawImage(w.Dimmed, full, full, GraphicsUnit.Pixel);

            PixelRect sel = _selection;
            bool showSel = !sel.IsEmpty && (_hasSelection || _drag == DragKind.NewSelection);
            if (showSel)
            {
                PixelRect local = sel.Intersect(mb);
                if (!local.IsEmpty)
                {
                    var r = new Rectangle(local.Left - mb.Left, local.Top - mb.Top, local.Width, local.Height);
                    g.DrawImage(w.Normal, r, r, GraphicsUnit.Pixel);
                }
            }

            g.CompositingMode = CompositingMode.SourceOver;
            g.PixelOffsetMode = PixelOffsetMode.Default;
            g.InterpolationMode = InterpolationMode.Default;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.TranslateTransform(-mb.Left, -mb.Top);

            if (showSel)
            {
                GraphicsState clipState = g.Save();
                g.SetClip(new Rectangle(sel.Left, sel.Top, sel.Width, sel.Height));
                foreach (var a in _annotations) a.Render(g);
                if (_current != null) _current.Render(g);
                if (_editingText != null) _editingText.Render(g, true);
                g.Restore(clipState);

                DrawSelectionFrame(g, sel);
                DrawSizeLabel(g, sel);
            }
            else if (_drag == DragKind.None)
            {
                DrawHint(g, w.Monitor);
            }

            if (_hasSelection && _drag == DragKind.None)
            {
                DrawPanel(g, _toolPanel);
                DrawPanel(g, _actionPanel);
                if (_paletteOpen) DrawPanel(g, _palettePanel);
                foreach (var b in _buttons) DrawButton(g, b);
                if (_hover != null) DrawTooltip(g, _hover);
            }
        }

        private void DrawSelectionFrame(Graphics g, PixelRect sel)
        {
            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.None;
            var r = new Rectangle(sel.Left, sel.Top, Math.Max(0, sel.Width - 1), Math.Max(0, sel.Height - 1));
            using (var white = new Pen(Color.White, 1))
            using (var dash = new Pen(Accent, 1) { DashStyle = DashStyle.Dash })
            {
                g.DrawRectangle(white, r);
                g.DrawRectangle(dash, r);
            }

            if (_hasSelection && _drag != DragKind.NewSelection)
            {
                using (var fill = new SolidBrush(Color.White))
                using (var border = new Pen(Accent, 1))
                {
                    foreach (var h in HandlePoints())
                    {
                        int hs = Dip(4, DpiAt(h.Value));
                        var hr = new Rectangle(h.Value.X - hs, h.Value.Y - hs, hs * 2, hs * 2);
                        g.FillRectangle(fill, hr);
                        g.DrawRectangle(border, hr);
                    }
                }
            }
            g.SmoothingMode = old;
        }

        private void DrawSizeLabel(Graphics g, PixelRect sel)
        {
            int dpi = DpiAt(sel.TopLeft);
            string text = string.Format(CultureInfo.InvariantCulture, "{0} x {1}", sel.Width, sel.Height);
            using (var font = new Font("Segoe UI", Dip(12, dpi), FontStyle.Regular, GraphicsUnit.Pixel))
            {
                SizeF size = g.MeasureString(text, font);
                int pad = Dip(4, dpi);
                int w = (int)Math.Ceiling(size.Width) + pad * 2, h = (int)Math.Ceiling(size.Height) + pad;
                DisplayMonitor m = _topology.MonitorAt(sel.TopLeft) ?? _topology.Primary;
                int x = sel.Left, y = sel.Top - h - Dip(4, dpi);
                if (m != null && y < m.Bounds.Top) y = sel.Top + Dip(4, dpi);
                if (m != null) x = Clamp(x, m.Bounds.Left, m.Bounds.Right - w);
                FillLabel(g, new Rectangle(x, y, w, h), text, font, pad);
            }
        }

        private void DrawHint(Graphics g, DisplayMonitor m)
        {
            int dpi = m.Dpi > 0 ? m.Dpi : DpiMath.DefaultDpi;
            string text = m.Bounds.Contains(_mouse)
                ? string.Format(CultureInfo.InvariantCulture, "Arraste para selecionar  •  Esc cancela  •  ({0}, {1})", _mouse.X, _mouse.Y)
                : "Arraste para selecionar  •  Esc cancela";
            using (var font = new Font("Segoe UI", Dip(13, dpi), FontStyle.Regular, GraphicsUnit.Pixel))
            {
                SizeF size = g.MeasureString(text, font);
                int pad = Dip(8, dpi);
                int w = (int)Math.Ceiling(size.Width) + pad * 2, h = (int)Math.Ceiling(size.Height) + pad;
                int x = m.Bounds.Left + (m.Bounds.Width - w) / 2, y = m.Bounds.Top + Dip(24, dpi);
                FillLabel(g, new Rectangle(x, y, w, h), text, font, pad);
            }
        }

        private static void FillLabel(Graphics g, Rectangle r, string text, Font font, int pad)
        {
            using (var bg = new SolidBrush(Color.FromArgb(210, 24, 24, 24)))
            using (var fg = new SolidBrush(Color.White))
            {
                g.FillRectangle(bg, r);
                g.DrawString(text, font, fg, r.X + pad, r.Y + pad / 2f);
            }
        }

        private static void DrawPanel(Graphics g, PixelRect p)
        {
            if (p.IsEmpty) return;
            var r = new Rectangle(p.Left, p.Top, p.Width - 1, p.Height - 1);
            using (var bg = new SolidBrush(Color.FromArgb(250, 250, 250)))
            using (var border = new Pen(Color.FromArgb(180, 180, 180), 1))
            {
                g.FillRectangle(bg, r);
                g.DrawRectangle(border, r);
            }
        }

        private void DrawButton(Graphics g, ToolbarButton b)
        {
            var r = new Rectangle(b.Rect.Left, b.Rect.Top, b.Rect.Width, b.Rect.Height);
            bool toggled = IsToggled(b.Id) || (b.Id == ButtonId.Palette && b.PaletteColor.ToArgb() == _color.ToArgb());
            bool enabled = IsEnabled(b.Id);
            if (toggled)
            {
                using (var fill = new SolidBrush(Color.FromArgb(0xCF, 0xE0, 0xF5))) g.FillRectangle(fill, r);
                using (var border = new Pen(Accent, 1)) g.DrawRectangle(border, r.X, r.Y, r.Width - 1, r.Height - 1);
            }
            else if (b == _hover && enabled)
            {
                using (var fill = new SolidBrush(Color.FromArgb(0xE3, 0xEE, 0xFA))) g.FillRectangle(fill, r);
            }
            Color fg = enabled ? Color.FromArgb(0x30, 0x30, 0x30) : Color.FromArgb(0xB0, 0xB0, 0xB0);
            ToolbarIcons.Draw(g, b.Id, r, fg, _color, _stroke, b.PaletteColor);
        }

        private bool IsToggled(ButtonId id)
        {
            switch (id)
            {
                case ButtonId.ToolPen: return _tool == OverlayTool.Pen;
                case ButtonId.ToolLine: return _tool == OverlayTool.Line;
                case ButtonId.ToolArrow: return _tool == OverlayTool.Arrow;
                case ButtonId.ToolRectangle: return _tool == OverlayTool.Rectangle;
                case ButtonId.ToolEllipse: return _tool == OverlayTool.Ellipse;
                case ButtonId.ToolMarker: return _tool == OverlayTool.Marker;
                case ButtonId.ToolText: return _tool == OverlayTool.Text;
                case ButtonId.ToolNumber: return _tool == OverlayTool.Number;
                case ButtonId.ToolRedact: return _tool == OverlayTool.Redact;
                case ButtonId.Color: return _paletteOpen;
                default: return false;
            }
        }

        private bool IsEnabled(ButtonId id)
        {
            if (id == ButtonId.Undo) return _annotations.Count > 0 || _editingText != null;
            if (id == ButtonId.Redo) return _redo.Count > 0;
            return true;
        }

        private void DrawTooltip(Graphics g, ToolbarButton b)
        {
            string text = b.Tooltip;
            if (b.Id == ButtonId.Color)
                text += string.Format(CultureInfo.InvariantCulture, " - espessura {0}", _stroke);
            DisplayMonitor m = _topology.MonitorAt(b.Rect.TopLeft) ?? _topology.Primary;
            int dpi = b.Dpi;
            using (var font = new Font("Segoe UI", Dip(12, dpi), FontStyle.Regular, GraphicsUnit.Pixel))
            {
                SizeF size = g.MeasureString(text, font);
                int pad = Dip(5, dpi);
                int w = (int)Math.Ceiling(size.Width) + pad * 2, h = (int)Math.Ceiling(size.Height) + pad;
                int x = _mouse.X + Dip(14, dpi), y = _mouse.Y + Dip(18, dpi);
                if (m != null)
                {
                    if (x + w > m.Bounds.Right) x = _mouse.X - w - Dip(8, dpi);
                    if (y + h > m.Bounds.Bottom) y = _mouse.Y - h - Dip(8, dpi);
                    x = Clamp(x, m.Bounds.Left, m.Bounds.Right - w);
                    y = Clamp(y, m.Bounds.Top, m.Bounds.Bottom - h);
                }
                FillLabel(g, new Rectangle(x, y, w, h), text, font, pad);
            }
        }
    }
}
