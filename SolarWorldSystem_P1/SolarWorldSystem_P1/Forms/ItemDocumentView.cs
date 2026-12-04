using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using SolarWorldERP.Helpers;
using SolarWorldERP.Services;

namespace SolarWorldERP.Forms
{
    /// <summary>The right side of the Inventory screen: one stock item drawn as a document. Display only.</summary>
    public class ItemDocumentView : Panel
    {
        private readonly ItemPaper _paper = new ItemPaper();
        private readonly Label _message = new Label();

        public ItemDocumentView()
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

        public void ShowDocument(ItemDoc doc)
        {
            _message.Visible = false;
            _paper.SetDocument(doc);
            _paper.Visible = true;
            Arrange();
            AutoScrollPosition = new Point(0, 0);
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

    /// <summary>The white sheet for a stock item. It draws everything itself and works out its own height.</summary>
    internal class ItemPaper : Control
    {
        private const int Pad = 40;
        private ItemDoc _doc;

        public ItemPaper()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        public void SetDocument(ItemDoc doc) { _doc = doc; }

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
            PaperDraw.Txt(g, draw, "INVENTORY ITEM", Theme.Small, Theme.Muted, Pad, 20, iw / 2);
            PaperDraw.Txt(g, draw, _doc.ItemName, PaperDraw.Big, Theme.Ink, Pad, 38, iw - 220);
            int wStatus = PaperDraw.Chip(g, draw, _doc.IsLowStock ? "Low stock" : "In stock", W - Pad, 24, _doc.IsLowStock ? "bad" : "ok", true);
            if (_doc.IsScarce) PaperDraw.Chip(g, draw, "Scarce", W - Pad - wStatus - 8, 24, "warn", true);

            // ----- Details -----
            y = 112;
            string[] labels = { "Code", "Unit", "Stock tag", "Ordering" };
            string[] values = { _doc.ItemCode, _doc.Unit, _doc.StockTag == "ForSale" ? "For sale" : "Project", _doc.IsScarce ? "Bulk, up to max level" : "Per project" };
            for (int i = 0; i < 4; i++)
            {
                int x = Pad + i * (iw / 4);
                PaperDraw.Txt(g, draw, labels[i], Theme.Small, Theme.Muted, x, y, iw / 4 - 8);
                PaperDraw.Txt(g, draw, values[i], Theme.Body, Theme.Ink, x, y + 18, iw / 4 - 8);
            }
            y += 58;
            PaperDraw.Line(g, draw, Pad, W - Pad, y);
            y += 20;

            // ----- Stock figures -----
            string[] cardLabels = { "On hand", "Reserved", "Available", "Incoming" };
            int[] cardValues = { _doc.QtyOnHand, _doc.QtyReserved, _doc.Available, _doc.QtyIncoming };
            int cw = (iw - 3 * 12) / 4;
            for (int i = 0; i < 4; i++)
            {
                int x = Pad + i * (cw + 12);
                PaperDraw.Box(g, draw, x, y, cw, 78, Color.White, true);
                PaperDraw.Txt(g, draw, cardLabels[i], Theme.Small, Theme.Muted, x + 14, y + 12, cw - 20);
                var color = (i == 2 && _doc.IsLowStock) ? Theme.Red : Theme.Ink;
                PaperDraw.Txt(g, draw, cardValues[i].ToString(), PaperDraw.Big, color, x + 14, y + 34, cw - 20);
            }
            y += 78 + 24;

            // ----- Stock level bar -----
            PaperDraw.Txt(g, draw, "Stock level", Theme.Bold, Theme.Ink, Pad, y, iw);
            y += 28;
            if (_doc.MaxStockLevel > 0)
            {
                double ratio = Math.Min(1.0, (double)_doc.Available / _doc.MaxStockLevel);
                double marker = Math.Min(1.0, (double)_doc.ReorderPoint / _doc.MaxStockLevel);
                if (draw)
                {
                    using (var back = UiDraw.Round(Pad, y, iw, 10, 5))
                    using (var backBrush = new SolidBrush(Theme.Hairline))
                        g.FillPath(backBrush, back);
                    if (ratio > 0)
                        using (var fill = UiDraw.Round(Pad, y, Math.Max(10, (float)(iw * ratio)), 10, 5))
                        using (var fillBrush = new SolidBrush(_doc.IsLowStock ? Theme.Red : Theme.Green))
                            g.FillPath(fillBrush, fill);
                    using (var pen = new Pen(Theme.Ink, 2f))
                        g.DrawLine(pen, (float)(Pad + iw * marker), y - 4, (float)(Pad + iw * marker), y + 14);
                }
                y += 20;
                PaperDraw.Txt(g, draw, "Available " + _doc.Available + "   \u00b7   reorder point " + _doc.ReorderPoint + " (the dark mark)   \u00b7   max level " + _doc.MaxStockLevel,
                              Theme.Small, Theme.Muted, Pad, y, iw);
                y += 30;
            }
            else
            {
                PaperDraw.Txt(g, draw, "Reorder point " + _doc.ReorderPoint + ". No maximum level is set for this item.", Theme.Body, Theme.Muted, Pad, y, iw);
                y += 34;
            }
            y += 12;

            // ----- Reserved for -----
            PaperDraw.Txt(g, draw, "Reserved for", Theme.Bold, Theme.Ink, Pad, y, iw);
            y += 26;
            if (_doc.Reservations.Count == 0)
            {
                PaperDraw.Txt(g, draw, "Nothing is reserved right now.", Theme.Body, Theme.Muted, Pad, y, iw);
                y += 30;
            }
            foreach (var r in _doc.Reservations)
            {
                PaperDraw.Line(g, draw, Pad, W - Pad, y);
                PaperDraw.Txt(g, draw, r.RfNumber + "  \u00b7  " + r.ProjectName, Theme.Body, Theme.Ink, Pad, y + 9, iw - 140);
                PaperDraw.RightTxt(g, draw, r.Qty + " reserved", Theme.Body, Theme.Ink, W - Pad, y + 9, 130);
                y += 36;
            }
            y += 16;

            // ----- Incoming -----
            PaperDraw.Txt(g, draw, "Incoming", Theme.Bold, Theme.Ink, Pad, y, iw);
            y += 26;
            if (_doc.Incoming.Count == 0)
            {
                PaperDraw.Txt(g, draw, "No approved order is waiting for this item.", Theme.Body, Theme.Muted, Pad, y, iw);
                y += 30;
            }
            foreach (var o in _doc.Incoming)
            {
                PaperDraw.Line(g, draw, Pad, W - Pad, y);
                PaperDraw.Txt(g, draw, o.PoNumber + "  \u00b7  " + o.SupplierName, Theme.Body, Theme.Ink, Pad, y + 9, iw - 190);
                PaperDraw.RightTxt(g, draw, o.Outstanding + " outstanding", Theme.Body, Theme.Ink, W - Pad, y + 9, 180);
                y += 36;
            }
            return y + Pad;
        }
    }
}