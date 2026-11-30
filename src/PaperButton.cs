using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

public class PaperButton : Button
{
    private readonly string kind;
    private bool hovering;
    private bool lockedField;
    private float scale = 1f;
    private Color clearColorField = Color.Empty;

    public PaperButton(string kind)
    {
        this.kind = kind;
        Name = kind;
        ApplyScale(1f);
        Margin = Padding.Empty;
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        Cursor = Cursors.Hand;
        UseVisualStyleBackColor = false;
        TabStop = false;
    }

    public bool Locked
    {
        get { return lockedField; }
        set { lockedField = value; }
    }

    public Color ClearColor
    {
        get { return clearColorField; }
        set { clearColorField = value; Invalidate(); }
    }

    public void ApplyScale(float newScale)
    {
        if (newScale < 0.5f)
        {
            newScale = 1f;
        }
        scale = newScale;
        if (kind == "delete-task" || kind == "remind")
        {
            Size = new Size(DpiHelper.Scale(18, scale), DpiHelper.Scale(18, scale));
        }
        else if (kind == "timer-play" || kind == "timer-reset")
        {
            Size = new Size(DpiHelper.Scale(24, scale), DpiHelper.Scale(24, scale));
        }
        else
        {
            Size = new Size(DpiHelper.Scale(28, scale), DpiHelper.Scale(26, scale));
        }
        Invalidate();
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        hovering = true;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        hovering = false;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        Color bg = !clearColorField.IsEmpty
            ? clearColorField
            : (Parent != null ? Parent.BackColor : BackColor);
        g.Clear(bg);

        g.SmoothingMode = SmoothingMode.AntiAlias;

        bool isDangerHover = hovering && (kind == "close" || kind == "delete-task");
        bool isActiveLocked = Locked && (kind == "pin" || kind == "timer" || kind == "remind");
        if (hovering || isActiveLocked)
        {
            Color fillColor;
            if (isDangerHover)
            {
                fillColor = Color.FromArgb(160, 56, 52);
            }
            else if (kind == "timer" && Locked)
            {
                fillColor = Color.FromArgb(62, 108, 176);
            }
            else if (kind == "remind" && Locked)
            {
                fillColor = Color.FromArgb(35, 196, 110, 36);
            }
            else if (isActiveLocked)
            {
                fillColor = Color.FromArgb(66, 75, 56);
            }
            else
            {
                fillColor = Color.FromArgb(25, 60, 52, 40);
            }

            float radius = DpiHelper.ScaleF((kind == "delete-task" || kind == "remind") ? 4.5f : 6f, scale);
            using (GraphicsPath fillPath = UiTheme.CreateRoundedRect(2f, 1.5f, Math.Max(1f, Width - 4f), Math.Max(1f, Height - 3f), radius))
            using (SolidBrush brush = new SolidBrush(fillColor))
            {
                g.FillPath(brush, fillPath);
            }
        }
        Color strokeColor;
        if ((isActiveLocked && kind != "remind") || isDangerHover)
        {
            strokeColor = Color.White;
        }
        else if (kind == "remind")
        {
            strokeColor = Locked ? Color.FromArgb(196, 98, 28) : Color.FromArgb(135, 125, 114);
        }
        else if (kind == "delete-task")
        {
            strokeColor = Color.FromArgb(135, 125, 114);
        }
        else
        {
            strokeColor = Color.FromArgb(62, 56, 49);
        }

        float penWidth = DpiHelper.ScaleF((kind == "delete-task" || kind == "remind") ? 1.3f : 1.45f, scale);
        using (Pen pen = new Pen(strokeColor, penWidth))
        {
            pen.StartCap = LineCap.Round;
            pen.EndCap = LineCap.Round;

            if (kind == "delete-task")
            {
                float pad = Math.Max(4.5f, Width * 0.28f);
                g.DrawLine(pen, pad, pad, Width - pad, Height - pad);
                g.DrawLine(pen, Width - pad, pad, pad, Height - pad);
            }
            else if (kind == "remind")
            {
                float s = Width / 18f;
                g.DrawEllipse(pen, 4f * s, 4.5f * s, 10f * s, 10f * s);
                g.DrawLine(pen, 9f * s, 6.8f * s, 9f * s, 9.5f * s);
                g.DrawLine(pen, 9f * s, 9.5f * s, 11.4f * s, 10.6f * s);
                g.DrawLine(pen, 4.2f * s, 3.6f * s, 6.2f * s, 2.3f * s);
                g.DrawLine(pen, 13.8f * s, 3.6f * s, 11.8f * s, 2.3f * s);
            }
            else if (kind == "timer-play")
            {
                float s = Width / 24f;
                using (SolidBrush fill = new SolidBrush(strokeColor))
                {
                    if (Locked)
                    {
                        float barW = 2.6f * s;
                        g.FillRectangle(fill, 7.5f * s, 6.5f * s, barW, 11f * s);
                        g.FillRectangle(fill, 13.8f * s, 6.5f * s, barW, 11f * s);
                    }
                    else
                    {
                        PointF[] tri = new PointF[]
                        {
                            new PointF(8.2f * s, 6.2f * s),
                            new PointF(17.5f * s, 12f * s),
                            new PointF(8.2f * s, 17.8f * s)
                        };
                        g.FillPolygon(fill, tri);
                    }
                }
            }
            else if (kind == "timer-reset")
            {
                float s = Width / 24f;
                g.DrawArc(pen, 6.2f * s, 6.5f * s, 11.6f * s, 11.6f * s, 40, 275);
                g.DrawLine(pen, 6.8f * s, 6.4f * s, 6.5f * s, 10.4f * s);
                g.DrawLine(pen, 6.8f * s, 6.4f * s, 10.6f * s, 7.1f * s);
            }
            else
            {
                float sx = Width / 28f;
                float sy = Height / 26f;

                if (kind == "timer")
                {
                    g.DrawLine(pen, 12f * sx, 6f * sy, 16f * sx, 6f * sy);
                    g.DrawLine(pen, 14f * sx, 6f * sy, 14f * sx, 8f * sy);
                    g.DrawEllipse(pen, 8.5f * sx, 8f * sy, 11f * sx, 11f * sy);
                    g.DrawLine(pen, 14f * sx, 10.6f * sy, 14f * sx, 13.5f * sy);
                    g.DrawLine(pen, 14f * sx, 13.5f * sy, 16.5f * sx, 15f * sy);
                }
                else if (kind == "passthrough")
                {
                    g.DrawLine(pen, 10f * sx, 7f * sy, 18f * sx, 7f * sy);
                    g.DrawLine(pen, 10f * sx, 19f * sy, 18f * sx, 19f * sy);
                    g.DrawLine(pen, 10f * sx, 7f * sy, 10f * sx, 10f * sy);
                    g.DrawLine(pen, 10f * sx, 16f * sy, 10f * sx, 19f * sy);
                    g.DrawLine(pen, 18f * sx, 7f * sy, 18f * sx, 10f * sy);
                    g.DrawLine(pen, 18f * sx, 16f * sy, 18f * sx, 19f * sy);
                    g.DrawLine(pen, 7f * sx, 13f * sy, 21f * sx, 13f * sy);
                    g.DrawLine(pen, 21f * sx, 13f * sy, 18f * sx, 10f * sy);
                    g.DrawLine(pen, 21f * sx, 13f * sy, 18f * sx, 16f * sy);
                }
                else if (kind == "minimize")
                {
                    g.DrawLine(pen, 9f * sx, 14f * sy, 19f * sx, 14f * sy);
                }
                else if (kind == "close")
                {
                    g.DrawLine(pen, 10f * sx, 9f * sy, 18f * sx, 17f * sy);
                    g.DrawLine(pen, 18f * sx, 9f * sy, 10f * sx, 17f * sy);
                }
                else
                {
                    g.DrawRectangle(pen, 9f * sx, 12f * sy, 10f * sx, 7f * sy);
                    if (Locked)
                    {
                        g.DrawArc(pen, 11f * sx, 7f * sy, 6f * sx, 7f * sy, 180, 180);
                        g.DrawLine(pen, 11f * sx, 10f * sy, 11f * sx, 12f * sy);
                        g.DrawLine(pen, 17f * sx, 10f * sy, 17f * sx, 12f * sy);
                    }
                    else
                    {
                        g.DrawArc(pen, 12f * sx, 6f * sy, 6f * sx, 7f * sy, 180, 180);
                        g.DrawLine(pen, 12f * sx, 9f * sy, 12f * sx, 12f * sy);
                    }
                    g.DrawLine(pen, 14f * sx, 15f * sy, 14f * sx, 16f * sy);
                }
            }
        }

        if (Focused && ShowFocusCues)
        {
            ControlPaint.DrawFocusRectangle(g, new Rectangle(3, 2, Math.Max(1, Width - 6), Math.Max(1, Height - 4)));
        }
    }
}
