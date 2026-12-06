using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using SolarWorldERP.Helpers;
using SolarWorldERP.Services;

namespace SolarWorldERP.Forms
{
    /// <summary>The right side of the Purchasing screen: one purchase order drawn as a document. Display only.</summary>
    public class PoDocumentView : Panel
    {
        private readonly PoPaper _paper = new PoPaper();
        private readonly Label _message = new Label();

        public PoDocumentView()
        {
            AutoScroll = true;
            BackColor = Theme.Canvas;
            Padding = new Padding(0, 0, 0, 28);
            SetStyle(ControlStyles.Selectable, true);
            TabStop = true;

            _message.Dock = DockStyle.Fill;
            _message.TextAlign = ContentAlignment.TopLeft;
            _message.Padding = new Padding(42, 40, 42, 40);
            _message.ForeColor = Theme.Muted;
            _message.Font = Theme.Body;

            _paper.Visible = false;
            _paper.MouseEnter += (s, e) => Focus();

            Controls.Add(_paper);
            Controls.Add(_message);
            Resize += (s, e) => Arrange();
        }

        public void ShowMessage(string text)
        {
            _paper.Visible = false;
            _message.Text = text;
            _message.Visible = true;
            AutoScrollPosition = new Point(0, 0);
        }

        public void ShowDocument(PoDocument doc)
        {
            _message.Visible = false;
            _paper.SetDocument(doc);
            _paper.Visible = true;
            Arrange();
            AutoScrollPosition = new Point(0, 0);
        }

        public void Print()
        {
            if (!_paper.Visible || _paper.Width <= 0 || _paper.Height <= 0) return;
            PaperPrint.Preview(this, _paper, "Purchase Order");
        }

        private void Arrange()
        {
            if (!_paper.Visible) return;
            int w = Math.Min(820, Math.Max(520, ClientSize.Width - 64));
            int left = Math.Max(24, (ClientSize.Width - w) / 2);
            _paper.SetBounds(left, 28, w, _paper.Height);
            _paper.Recalculate();
        }
    }

    /// <summary>The white sheet for a purchase order. It draws everything itself and works out its own height.</summary>
    internal class PoPaper : Control
    {
        private const int Pad = 40;
        private PoDocument _doc;

        public PoPaper()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        public void SetDocument(PoDocument doc) { _doc = doc; }

        public void Recalculate()
        {
            if (_doc == null) return;
            using (var bmp = new Bitmap(1, 1))
            using (var g = Graphics.FromImage(bmp))
                Height = Render(g, false);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (_doc != null) Render(e.Graphics, true);
        }

        private int Render(Graphics g, bool draw)
        {
            int W = Width, iw = W - Pad * 2, y;
            if (draw)
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Theme.Canvas);
                using (var path = UiDraw.Round(0, 0, W - 1, Height - 1, 8))
                using (var white = new SolidBrush(Color.White))
                using (var border = new Pen(Theme.Hairline))
                using (var band = new SolidBrush(Theme.NavyTint))
                {
                    g.FillPath(white, path);
                    g.SetClip(path);
                    g.FillRectangle(band, 0, 0, W, 92);
                    g.ResetClip();
                    g.DrawPath(border, path);
                }
            }

            // ----- Header -----
            PaperDraw.Txt(g, draw, "PURCHASE ORDER", Theme.Small, Theme.Muted, Pad, 20, iw / 2);
            PaperDraw.Txt(g, draw, _doc.PoNumber, PaperDraw.Big, Theme.Ink, Pad, 38, iw);
            string statusText, statusKind;
            PoStatus(out statusText, out statusKind);
            PaperDraw.Chip(g, draw, statusText, W - Pad, 24, statusKind, true);

            y = 112;
            if (_doc.Status == "Cancelled" && !string.IsNullOrWhiteSpace(_doc.Remarks))
            {
                var flags = TextFormatFlags.Left | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
                int textH = TextRenderer.MeasureText(_doc.Remarks, Theme.Body, new Size(iw - 32, 0), flags).Height;
                int boxH = 12 + 20 + textH + 14;
                PaperDraw.Box(g, draw, Pad, y, iw, boxH, Theme.RedTint, false);
                PaperDraw.Txt(g, draw, "Cancelled", PaperDraw.SmallBold, Theme.Red, Pad + 16, y + 12, iw - 32);
                if (draw) TextRenderer.DrawText(g, _doc.Remarks, Theme.Body, new Rectangle(Pad + 16, y + 34, iw - 32, textH + 2), Theme.Ink, flags);
                y += boxH + 18;
            }

            // ----- Details -----
            string[] labels = { "Supplier", "Purpose", "Expected", "Created" };
            string[] values =
            {
                _doc.SupplierName,
                _doc.RfNumber == null ? "Stock replenishment" : _doc.RfNumber + " \u00b7 " + _doc.ProjectName,
                _doc.ExpectedDate.HasValue ? _doc.ExpectedDate.Value.ToString("d MMM yyyy") : "Not set",
                _doc.DateCreated.ToString("d MMM yyyy") + " by " + (_doc.CreatedBy ?? "?")
            };
            for (int i = 0; i < 4; i++)
            {
                int x = Pad + i * (iw / 4);
                PaperDraw.Txt(g, draw, labels[i], Theme.Small, Theme.Muted, x, y, iw / 4 - 8);
                PaperDraw.Txt(g, draw, values[i], Theme.Body, Theme.Ink, x, y + 18, iw / 4 - 8);
            }
            y += 58;
            PaperDraw.Txt(g, draw, "Pickup address", Theme.Small, Theme.Muted, Pad, y, iw);
            PaperDraw.Txt(g, draw, string.IsNullOrWhiteSpace(_doc.SupplierAddress) ? "Not set" : _doc.SupplierAddress, Theme.Body, Theme.Ink, Pad, y + 18, iw);
            y += 52;
            if (_doc.Status != "Cancelled" && !string.IsNullOrWhiteSpace(_doc.Remarks))
            {
                PaperDraw.Txt(g, draw, "Reason", Theme.Small, Theme.Muted, Pad, y, iw);
                PaperDraw.Txt(g, draw, _doc.Remarks, Theme.Body, Theme.Ink, Pad, y + 18, iw);
                y += 52;
            }
            PaperDraw.Line(g, draw, Pad, W - Pad, y);
            y += 12;

            // ----- Items -----
            int rOrd = Pad + (int)(iw * 0.50), rRec = Pad + (int)(iw * 0.62), rOut = Pad + (int)(iw * 0.76), rCost = Pad + (int)(iw * 0.88), rTot = Pad + iw;
            PaperDraw.Txt(g, draw, "ITEM", Theme.Small, Theme.Muted, Pad, y, 200);
            PaperDraw.RightTxt(g, draw, "ORDERED", Theme.Small, Theme.Muted, rOrd, y);
            PaperDraw.RightTxt(g, draw, "RECEIVED", Theme.Small, Theme.Muted, rRec, y);
            PaperDraw.RightTxt(g, draw, "OUTSTANDING", Theme.Small, Theme.Muted, rOut, y);
            PaperDraw.RightTxt(g, draw, "UNIT COST", Theme.Small, Theme.Muted, rCost, y);
            PaperDraw.RightTxt(g, draw, "TOTAL", Theme.Small, Theme.Muted, rTot, y);
            y += 24;

            foreach (var l in _doc.Lines)
            {
                PaperDraw.Line(g, draw, Pad, W - Pad, y);
                PaperDraw.Txt(g, draw, l.ItemName, Theme.Body, Theme.Ink, Pad, y + 10, rOrd - 90 - Pad - 12);
                PaperDraw.RightTxt(g, draw, l.Ordered.ToString(), Theme.Body, Theme.Ink, rOrd, y + 10);
                PaperDraw.RightTxt(g, draw, l.Received.ToString(), Theme.Body, Theme.Ink, rRec, y + 10);
                PaperDraw.RightTxt(g, draw, l.Outstanding.ToString(), l.Outstanding > 0 ? Theme.Bold : Theme.Body, l.Outstanding > 0 ? Theme.Red : Theme.Ink, rOut, y + 10);
                PaperDraw.RightTxt(g, draw, l.UnitCost.HasValue ? l.UnitCost.Value.ToString("N2") : "-", Theme.Body, Theme.Ink, rCost, y + 10);
                PaperDraw.RightTxt(g, draw, l.Total.HasValue ? l.Total.Value.ToString("N2") : "-", Theme.Body, Theme.Ink, rTot, y + 10);
                y += 38;
            }
            PaperDraw.Line(g, draw, Pad, W - Pad, y);
            if (_doc.OrderTotal.HasValue)
            {
                PaperDraw.RightTxt(g, draw, "Order total   PHP " + _doc.OrderTotal.Value.ToString("N2"), Theme.Bold, Theme.Ink, rTot, y + 10, 320);
                y += 34;
            }
            y += 18;

            // ----- Pickups -----
            PaperDraw.Txt(g, draw, "Pickups", Theme.Bold, Theme.Ink, Pad, y, iw);
            y += 26;
            if (_doc.Deliveries.Count == 0)
            {
                PaperDraw.Txt(g, draw, "No pickup has been created yet. It is created when the owner approves the order.", Theme.Body, Theme.Muted, Pad, y, iw);
                y += 30;
            }
            foreach (var d in _doc.Deliveries)
            {
                PaperDraw.Box(g, draw, Pad, y, iw, 58, Color.White, true);
                PaperDraw.Txt(g, draw, d.Number + (string.IsNullOrWhiteSpace(d.DrNumber) ? "" : "  \u00b7  DR " + d.DrNumber), Theme.Bold, Theme.Ink, Pad + 16, y + 10, iw - 260);
                PaperDraw.Txt(g, draw, DeliveryDetail(d), Theme.Small, Theme.Muted, Pad + 16, y + 34, iw - 260);
                string text, kind;
                DeliveryStatus(d.Status, out text, out kind);
                PaperDraw.Chip(g, draw, text, Pad + iw - 14, y + 18, kind, true);
                y += 68;
            }
            y += 12;

            // ----- Supplier quotations -----
            if (_doc.Quotations != null && _doc.Quotations.Count > 0)
            {
                PaperDraw.Txt(g, draw, "Supplier quotations", Theme.Bold, Theme.Ink, Pad, y, iw);
                y += 26;
                foreach (var q in _doc.Quotations)
                {
                    PaperDraw.Line(g, draw, Pad, W - Pad, y);
                    PaperDraw.Txt(g, draw, q.SupplierName, q.IsSelected ? Theme.Bold : Theme.Body, Theme.Ink, Pad, y + 9, iw - 240);
                    PaperDraw.RightTxt(g, draw, "PHP " + q.TotalQuoted.ToString("N2") + (q.IsComplete ? "" : " (partial)"),
                                       q.IsSelected ? Theme.Bold : Theme.Body, Theme.Ink, W - Pad - (q.IsSelected ? 96 : 0), y + 9, 200);
                    if (q.IsSelected)
                        PaperDraw.Chip(g, draw, "Selected", W - Pad, y + 7, "ok", true);
                    y += 36;
                }
                PaperDraw.Line(g, draw, Pad, W - Pad, y);
                y += 18;
            }

            // ----- Supplier payment (manual, outside the system) -----
            PaperDraw.Txt(g, draw, "Supplier payment (manual, outside the system)", Theme.Bold, Theme.Ink, Pad, y, iw);
            y += 26;
            PaperDraw.Box(g, draw, Pad, y, iw, 48, Color.White, true);
            string payDesc = _doc.PaymentStatus == "Paid"
                ? "Marked paid by " + (_doc.PaidBy ?? "Owner") + (_doc.DatePaid.HasValue ? " on " + _doc.DatePaid.Value.ToString("d MMM yyyy HH:mm") : "") + "."
                : _doc.PaymentStatus == "Unpaid"
                    ? "The owner records payment here after paying the supplier."
                    : "Payment is not due until the owner approves this order.";
            string payChip = _doc.PaymentStatus == "Paid" ? "Paid (manual)" : _doc.PaymentStatus == "Unpaid" ? "Unpaid (manual)" : "Not due yet";
            string payKind = _doc.PaymentStatus == "Paid" ? "ok" : _doc.PaymentStatus == "Unpaid" ? "warn" : "neu";
            PaperDraw.Txt(g, draw, payDesc, Theme.Small, Theme.Muted, Pad + 16, y + 16, iw - 180);
            PaperDraw.Chip(g, draw, payChip, Pad + iw - 14, y + 13, payKind, true);
            y += 72;

            // ----- Activity -----
            PaperDraw.Txt(g, draw, "Activity", Theme.Bold, Theme.Ink, Pad, y, iw);
            y += 28;
            for (int i = 0; i < _doc.Events.Count; i++)
            {
                var ev = _doc.Events[i];
                bool last = i == _doc.Events.Count - 1;
                if (draw)
                {
                    if (!last) using (var p = new Pen(Theme.Hairline)) g.DrawLine(p, Pad + 5, y + 14, Pad + 5, y + 36);
                    using (var b = new SolidBrush(last ? Theme.Navy : ColorTranslator.FromHtml("#BDB8AC"))) g.FillEllipse(b, Pad + 1.5f, y + 5.5f, 7, 7);
                }
                PaperDraw.Txt(g, draw, ev.When.ToString("dd MMM HH:mm"), Theme.Small, Theme.Muted, Pad + 20, y + 2, 100);
                PaperDraw.Txt(g, draw, ev.Actor, PaperDraw.SmallBold, Theme.Ink, Pad + 124, y + 2, 120);
                PaperDraw.Txt(g, draw, ev.Text, Theme.Body, Theme.Ink, Pad + 250, y, iw - 250);
                y += 28;
            }
            return y + Pad;
        }

        private void PoStatus(out string text, out string kind)
        {
            switch (_doc.Status)
            {
                case "Draft": text = "Draft"; kind = "neu"; break;
                case "PendingApproval": text = "Awaiting owner approval"; kind = "warn"; break;
                case "Ordered": text = "Ordered \u00b7 " + _doc.Outstanding + " outstanding"; kind = "warn"; break;
                case "PartiallyReceived": text = "Partly received \u00b7 " + _doc.Outstanding + " outstanding"; kind = "warn"; break;
                case "Completed": text = "Completed"; kind = "ok"; break;
                case "Cancelled": text = "Cancelled"; kind = "bad"; break;
                default: text = _doc.Status; kind = "neu"; break;
            }
        }

        private static void DeliveryStatus(string status, out string text, out string kind)
        {
            switch (status)
            {
                case "Pending": text = "Waiting for the driver"; kind = "warn"; break;
                case "PickedUp": text = "On the way"; kind = "warn"; break;
                case "Delivered": text = "At the office"; kind = "warn"; break;
                case "Received": text = "Received"; kind = "ok"; break;
                case "Cancelled": text = "Cancelled"; kind = "bad"; break;
                default: text = status; kind = "neu"; break;
            }
        }

        private static string DeliveryDetail(PoDelivery d)
        {
            if (d.Received.HasValue) return "Received " + d.Received.Value.ToString("d MMM") + (string.IsNullOrWhiteSpace(d.ReportNumber) ? "" : "  \u00b7  " + d.ReportNumber);
            if (d.Delivered.HasValue) return "Delivered to the office " + d.Delivered.Value.ToString("d MMM") + "  \u00b7  receiving report due";
            if (d.PickedUp.HasValue) return "Picked up " + d.PickedUp.Value.ToString("d MMM") + "  \u00b7  on the way to the office";
            return d.ExpectedDate.HasValue ? "Expected " + d.ExpectedDate.Value.ToString("d MMM yyyy") : "Waiting for the driver";
        }
    }

    /// <summary>Small drawing helpers shared by paper controls. They only draw when draw = true, so one method can also measure.</summary>
    internal static class PaperDraw
    {
        public static readonly Font Big = new Font("Segoe UI", 20f, FontStyle.Bold);
        public static readonly Font SmallBold = new Font("Segoe UI", 8.5f, FontStyle.Bold);

        public static void Txt(Graphics g, bool draw, string text, Font font, Color color, int x, int y, int w)
        {
            if (draw)
                TextRenderer.DrawText(g, text ?? "", font, new Rectangle(x, y, Math.Max(10, w), font.Height + 6), color,
                                      TextFormatFlags.Left | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        }

        public static void RightTxt(Graphics g, bool draw, string text, Font font, Color color, int right, int y, int width = 90)
        {
            if (draw)
                TextRenderer.DrawText(g, text, font, new Rectangle(right - width, y, width, font.Height + 6), color,
                                      TextFormatFlags.Right | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        }

        public static void Line(Graphics g, bool draw, int x1, int x2, int y)
        {
            if (draw) using (var p = new Pen(Theme.Hairline)) g.DrawLine(p, x1, y, x2, y);
        }

        public static void Box(Graphics g, bool draw, int x, int y, int w, int h, Color fill, bool border)
        {
            if (!draw) return;
            using (var path = UiDraw.Round(x, y, w, h, 8))
            using (var b = new SolidBrush(fill))
            {
                g.FillPath(b, path);
                if (border) using (var p = new Pen(Theme.Hairline)) g.DrawPath(p, path);
            }
        }

        public static int Chip(Graphics g, bool draw, string text, int x, int y, string kind, bool rightAlign)
        {
            Color fg, bg;
            switch (kind)
            {
                case "ok": fg = Theme.Green; bg = Theme.GreenTint; break;
                case "warn": fg = Theme.AmberText; bg = Theme.AmberTint; break;
                case "bad": fg = Theme.Red; bg = Theme.RedTint; break;
                default: fg = Theme.Muted; bg = Theme.Hairline; break;
            }
            int w = TextRenderer.MeasureText(text, SmallBold, new Size(1000, 0), TextFormatFlags.NoPadding).Width + 20;
            int left = rightAlign ? x - w : x;
            if (draw)
            {
                using (var path = UiDraw.Round(left, y, w, 22, 11))
                using (var b = new SolidBrush(bg))
                    g.FillPath(b, path);
                TextRenderer.DrawText(g, text, SmallBold, new Rectangle(left, y, w, 22), fg,
                                      TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            }
            return w;
        }
    }

    internal static class PaperPrint
    {
        public static void Preview(IWin32Window owner, Control paper, string title)
        {
            using (var bmp = new Bitmap(paper.Width, paper.Height))
            using (var pd = new System.Drawing.Printing.PrintDocument())
            using (var dlg = new PrintPreviewDialog())
            {
                paper.DrawToBitmap(bmp, new Rectangle(0, 0, paper.Width, paper.Height));
                pd.DocumentName = title;
                pd.PrintPage += (s, e) =>
                {
                    var m = e.MarginBounds;
                    float scale = Math.Min((float)m.Width / bmp.Width, (float)m.Height / bmp.Height);
                    int w = (int)(bmp.Width * scale);
                    int h = (int)(bmp.Height * scale);
                    e.Graphics.DrawImage(bmp, m.Left, m.Top, w, h);
                };
                dlg.Document = pd;
                dlg.Width = 900;
                dlg.Height = 700;
                dlg.ShowDialog(owner);
            }
        }
    }
}