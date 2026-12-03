using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

class CrimsonEyeNativeWallpaper : Form
{
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] static extern IntPtr FindWindow(string lpClassName, string lpWindowName);
    [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam, uint fuFlags, uint uTimeout, out IntPtr lpdwResult);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);
    [DllImport("user32.dll")] static extern IntPtr FindWindowEx(IntPtr hwndParent, IntPtr hwndChildAfter, string lpszClass, string lpszWindow);
    [DllImport("user32.dll")] static extern IntPtr SetParent(IntPtr hWndChild, IntPtr hWndNewParent);
    [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT lpPoint);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vKey);

    delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    struct POINT { public int X; public int Y; }

    private const string RAMP_RAW = " .'`^,:;i!l><~+-_?][}{1)(|/tfjrxnvczXJCLQ0OZmwq*#MW&8%B@$";
    private const int ASCII_DETAIL = 155;
    private const float EYE_SIZE = 0.72f;
    private const float MOUSE_SENS = 1.0f;
    private const float BLINK_SPEED = 0.55f;
    private const float BLINK_INTERVAL = 8.0f;
    private const float ACCENT_R = 0.78f, ACCENT_G = 0.08f, ACCENT_B = 0.10f;

    private const int PAL_GRAY = 16;
    private const int PAL_ACC = 16;
    private const int PAL_MIX = 16;
    private const int PAL_TOTAL = PAL_GRAY + PAL_ACC + PAL_MIX;

    private int W, H, eyeCols, eyeRows;
    private int cellW, cellH, offX, offY;
    private int[] atlasPixels;
    private int atlasStride;

    private const int TexW = 512, TexH = 512;
    private float[] texR, texG, texB;

    private float[] grain, tAx, tAy, tNx, tNy, tNz, tTiltX, tTiltY, tArch, tSkinN, tLashU, tLashL, tVignette, tPullMask;
    private int[] rowShift;

    private float yaw = 0f, pitch = 0f, vyaw = 0f, vpitch = 0f, pupilScale = 1.0f;
    private float targetMX = 0f, targetMY = 0f;
    private int lastCursorX = -1, lastCursorY = -1;
    private double lastMoveTime = 0.0;
    private float clickPulse = 0f, glitchPulse = 0f;
    private float blinkT = -1.0f, nextBlink = 5.5f;
    private bool prevLButton = false;

    private Bitmap frameBuffer;
    private int[] framePixels;
    private System.Diagnostics.Stopwatch stopwatch;
    private double prevTime;

    public CrimsonEyeNativeWallpaper()
    {
        W = Screen.PrimaryScreen.Bounds.Width;
        H = Screen.PrimaryScreen.Bounds.Height;

        this.FormBorderStyle = FormBorderStyle.None;
        this.StartPosition = FormStartPosition.Manual;
        this.Location = new Point(0, 0);
        this.Size = new Size(W, H);
        this.BackColor = Color.FromArgb(3, 3, 4);
        this.ShowInTaskbar = false;
        this.DoubleBuffered = true;

        BuildProceduralTexture();
        InitGrid();
        BuildGlyphAtlas();

        frameBuffer = new Bitmap(W, H, PixelFormat.Format32bppRgb);
        framePixels = new int[W * H];

        stopwatch = System.Diagnostics.Stopwatch.StartNew();
        prevTime = 0.0;

        Timer timer = new Timer();
        timer.Interval = 33; // ~30 FPS for low CPU usage
        timer.Tick += (s, e) =>
        {
            StepAndRender();
            this.Invalidate();
        };
        timer.Start();
    }

    private static float Pow3(float x) { return x * x * x; }
    private static float Pow4(float x) { float x2 = x * x; return x2 * x2; }
    private static float Pow6(float x) { float x3 = x * x * x; return x3 * x3; }
    private static float Pow7(float x) { float x2 = x * x; float x4 = x2 * x2; return x4 * x2 * x; }
    private static float Pow8(float x) { float x2 = x * x; float x4 = x2 * x2; return x4 * x4; }
    private static float Pow9(float x) { float x2 = x * x; float x4 = x2 * x2; return x4 * x4 * x; }
    private static float Pow10(float x) { float x2 = x * x; float x4 = x2 * x2; return x4 * x4 * x2; }
    private static float Pow11(float x) { float x2 = x * x; float x4 = x2 * x2; return x4 * x4 * x2 * x; }
    private static float Pow12(float x) { float x3 = x * x * x; float x6 = x3 * x3; return x6 * x6; }
    private static float Pow14(float x) { float x2 = x * x; float x4 = x2 * x2; float x8 = x4 * x4; return x8 * x4 * x2; }

    private static float HashNoise(float x, float y, float s)
    {
        return 0.5f + 0.5f * (
            (float)Math.Sin(x * 2.3f + y * 3.1f + s) * 0.45f +
            (float)Math.Cos(x * 5.7f - y * 4.9f + s * 1.6f) * 0.30f +
            (float)Math.Sin(x * 13.1f + y * 11.7f - s * 2.1f) * 0.15f +
            (float)Math.Cos(x * 27.3f - y * 23.9f + s * 0.7f) * 0.10f
        );
    }

    private static float Smoothstep(float e0, float e1, float x)
    {
        float t = Math.Max(0f, Math.Min(1f, (x - e0) / (e1 - e0 + 1e-6f)));
        return t * t * (3f - 2f * t);
    }

    private void BuildProceduralTexture()
    {
        texR = new float[TexW * TexH];
        texG = new float[TexW * TexH];
        texB = new float[TexW * TexH];

        for (int y = 0; y < TexH; y++)
        {
            float v = (float)y / (TexH - 1);
            float dv = v - 0.50f;
            for (int x = 0; x < TexW; x++)
            {
                float u = (float)x / (TexW - 1);
                float du = u - 0.50f;
                float rad = (float)Math.Sqrt(du * du + dv * dv);
                double ang = Math.Atan2(dv, du);

                float n1 = HashNoise(u * 6.5f, v * 6.5f, 1.3f);
                float n2 = HashNoise(u * 14.0f, v * 14.0f, 3.7f);
                float n3 = HashNoise(u * 29.0f, v * 29.0f, 7.1f);
                float fbm = 0.52f * n1 + 0.32f * n2 + 0.16f * n3;

                float r1 = (float)Math.Abs(Math.Sin(ang * 8.0 + n1 * 1.4));
                float r2 = (float)Math.Abs(Math.Cos(ang * 15.0 - rad * 18.0));
                float r3 = (float)Math.Abs(Math.Sin(ang * 27.0 + Math.Sin(rad * 22.0) * 1.8));
                float rays = 0.48f * Pow3(r1) + 0.36f * Pow4(r2) + 0.28f * (r3 * r3);

                float dMid = rad - 0.17f;
                float irisPatch = Math.Max(0f, Math.Min(1f, 0.28f + 0.52f * fbm + 0.42f * rays - 0.38f * (float)Math.Exp(-(dMid * dMid) / 0.008)));
                float irR = Math.Min(1f, 0.42f + 0.58f * irisPatch);
                float irG = Math.Max(0f, Math.Min(1f, (irisPatch - 0.24f) * 1.05f));
                float irB = Math.Max(0f, Math.Min(1f, (irisPatch - 0.22f) * 1.08f));

                float duC = u - 0.26f, dvC = v - 0.78f;
                float duB = u - 0.72f, dvB = v - 0.22f;
                float cheekBias = (float)Math.Exp(-(duC * duC / 0.08f + dvC * dvC / 0.06f)) * 0.42f;
                float browBias = (float)Math.Exp(-(duB * duB / 0.10f + dvB * dvB / 0.05f)) * 0.24f;
                float skinV = Math.Max(0f, Math.Min(1f, fbm * 0.88f + cheekBias + browBias - 0.16f));
                float skR = Math.Min(1f, skinV * 1.12f);
                float skG = Math.Max(0f, Math.Min(1f, (skinV - 0.28f) * 1.25f));
                float skB = Math.Max(0f, Math.Min(1f, (skinV - 0.26f) * 1.25f));

                float inIris = Smoothstep(0.38f, 0.30f, rad);
                int p = y * TexW + x;
                texR[p] = irR * inIris + skR * (1f - inIris);
                texG[p] = irG * inIris + skG * (1f - inIris);
                texB[p] = irB * inIris + skB * (1f - inIris);
            }
        }
    }

    private void InitGrid()
    {
        eyeCols = ASCII_DETAIL;
        cellW = Math.Max(4, W / eyeCols);
        cellH = Math.Max(6, (int)Math.Round(cellW * 1.46));
        eyeCols = W / cellW;
        eyeRows = H / cellH;
        offX = (W - eyeCols * cellW) / 2;
        offY = (H - eyeRows * cellH) / 2;

        int n = eyeCols * eyeRows;
        grain = new float[n];
        tAx = new float[n];
        tAy = new float[n];
        tNx = new float[n];
        tNy = new float[n];
        tNz = new float[n];
        tTiltX = new float[n];
        tTiltY = new float[n];
        tArch = new float[n];
        tSkinN = new float[n];
        tLashU = new float[n];
        tLashL = new float[n];
        tVignette = new float[n];
        tPullMask = new float[n];
        rowShift = new int[eyeRows + 4];

        float unitPx = Math.Min(W * 0.5625f, H) * 0.50f * EYE_SIZE;
        float invUnit = 1.0f / Math.Max(10f, unitPx);
        float halfW = W * 0.5f, halfH = H * 0.5f;
        float rSphere = 1.18f, rSphere2 = rSphere * rSphere, invR = 1.0f / rSphere;
        uint s = 6661337u;

        for (int r = 0; r < eyeRows; r++)
        {
            float py = offY + (r + 0.5f) * cellH;
            float ay = (py - halfH) * invUnit;
            float nyScreen = (py - halfH) / Math.Max(1f, halfH);
            for (int c = 0; c < eyeCols; c++)
            {
                int idx = r * eyeCols + c;
                float px = offX + (c + 0.5f) * cellW;
                float ax = (px - halfW) * invUnit;
                float nxScreen = (px - halfW) / Math.Max(1f, halfW);

                tAx[idx] = ax;
                tAy[idx] = ay;
                tNx[idx] = ax * invR;
                tNy[idx] = ay * invR;
                float r2 = ax * ax + ay * ay;
                tNz[idx] = r2 < rSphere2 ? (float)Math.Sqrt(rSphere2 - r2) * invR : 0.0f;

                float tx = ax * 0.97f + ay * 0.20f;
                float ty = -ax * 0.20f + ay * 0.97f;
                tTiltX[idx] = tx;
                tTiltY[idx] = ty;
                float abx = Math.Abs(tx);
                if (abx < 1.46f)
                {
                    float u = 1.0f - (tx / 1.46f) * (tx / 1.46f);
                    tArch[idx] = (float)Math.Pow(Math.Max(0f, u), 0.86);
                }
                else
                {
                    tArch[idx] = 0.0f;
                }

                tPullMask[idx] = Smoothstep(1.68f, 0.95f, abx) * Smoothstep(1.55f, 0.35f, Math.Abs(ty));
                float ed = (float)Math.Sqrt((nxScreen * 0.92f) * (nxScreen * 0.92f) + (nyScreen * 0.96f) * (nyScreen * 0.96f));
                tVignette[idx] = 1.0f - Smoothstep(0.68f, 1.18f, ed) * 0.82f;

                tSkinN[idx] = HashNoise(ax * 7.8f, ay * 8.8f, 2.4f);
                tLashU[idx] =
                    (float)Math.Sin(tx * 28.0 + Math.Sin(ty * 17.0) * 2.2) +
                    0.62f * (float)Math.Cos(tx * 53.0 - ty * 12.0) +
                    0.25f * (float)Math.Sin(tx * 89.0 + ty * 7.0);
                tLashL[idx] =
                    (float)Math.Sin(tx * 24.0 - Math.Cos(ty * 15.0) * 1.9) +
                    0.55f * (float)Math.Cos(tx * 47.0 + ty * 11.0);

                s = s * 1664525u + 1013904223u;
                grain[idx] = ((s / 4294967296.0f) - 0.5f) * 0.14f;
            }
        }
    }

    private void BuildGlyphAtlas()
    {
        int rampLen = RAMP_RAW.Length;
        int aw = rampLen * cellW;
        int ah = PAL_TOTAL * cellH;
        atlasStride = aw;

        using (Bitmap bmp = new Bitmap(aw, ah, PixelFormat.Format32bppRgb))
        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.FromArgb(3, 3, 4));
            g.TextRenderingHint = TextRenderingHint.SingleBitPerPixelGridFit;
            float fontSize = Math.Max(8f, cellH * 0.92f);
            using (Font font = new Font("Consolas", fontSize, FontStyle.Bold, GraphicsUnit.Pixel))
            {
                for (int p = 0; p < PAL_TOTAL; p++)
                {
                    float r = 0f, gr = 0f, b = 0f;
                    if (p < PAL_GRAY)
                    {
                        float k = 0.16f + ((float)p / (PAL_GRAY - 1)) * 0.78f;
                        r = k * 0.95f; gr = k * 0.96f; b = k * 0.99f;
                    }
                    else if (p < PAL_GRAY + PAL_ACC)
                    {
                        int idx = p - PAL_GRAY;
                        float k = 0.14f + ((float)idx / (PAL_ACC - 1)) * 0.88f;
                        r = Math.Min(1f, ACCENT_R * k);
                        gr = Math.Min(1f, (ACCENT_G + 0.015f) * k);
                        b = Math.Min(1f, (ACCENT_B + 0.020f) * k);
                    }
                    else
                    {
                        int idx = p - (PAL_GRAY + PAL_ACC);
                        float m = (float)idx / (PAL_MIX - 1);
                        r = Math.Min(1f, ACCENT_R * 0.94f * (1f - m) + 0.88f * m);
                        gr = Math.Min(1f, (ACCENT_G + 0.02f) * (1f - m) + 0.89f * m);
                        b = Math.Min(1f, (ACCENT_B + 0.025f) * (1f - m) + 0.92f * m);
                    }

                    using (SolidBrush br = new SolidBrush(Color.FromArgb((int)(r * 255), (int)(gr * 255), (int)(b * 255))))
                    {
                        int py = p * cellH;
                        for (int i = 1; i < rampLen; i++)
                        {
                            g.DrawString(RAMP_RAW[i].ToString(), font, br, i * cellW - 1, py);
                        }
                    }
                }
            }

            BitmapData bd = bmp.LockBits(new Rectangle(0, 0, aw, ah), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
            atlasPixels = new int[aw * ah];
            Marshal.Copy(bd.Scan0, atlasPixels, 0, atlasPixels.Length);
            bmp.UnlockBits(bd);
        }
    }

    private void SampleTexBilinear(float u, float v, out float sr, out float sg, out float sb)
    {
        float fx = Math.Max(0f, Math.Min(TexW - 1.001f, u * (TexW - 1)));
        float fy = Math.Max(0f, Math.Min(TexH - 1.001f, v * (TexH - 1)));
        int x0 = (int)fx, y0 = (int)fy;
        float dx = fx - x0, dy = fy - y0;
        float w00 = (1f - dx) * (1f - dy), w10 = dx * (1f - dy);
        float w01 = (1f - dx) * dy, w11 = dx * dy;
        int p00 = y0 * TexW + x0;
        int p10 = p00 + 1;
        int p01 = p00 + TexW;
        int p11 = p01 + 1;

        sr = texR[p00] * w00 + texR[p10] * w10 + texR[p01] * w01 + texR[p11] * w11;
        sg = texG[p00] * w00 + texG[p10] * w10 + texG[p01] * w01 + texG[p11] * w11;
        sb = texB[p00] * w00 + texB[p10] * w10 + texB[p01] * w01 + texB[p11] * w11;
    }

    private void StepAndRender()
    {
        double t = stopwatch.Elapsed.TotalSeconds;
        float dt = (float)Math.Min(0.05, Math.Max(0.001, t - prevTime));
        prevTime = t;

        POINT pt;
        if (GetCursorPos(out pt))
        {
            if (pt.X != lastCursorX || pt.Y != lastCursorY)
            {
                lastCursorX = pt.X;
                lastCursorY = pt.Y;
                targetMX = Math.Max(-1f, Math.Min(1f, ((float)pt.X / W) * 2f - 1f));
                targetMY = Math.Max(-1f, Math.Min(1f, ((float)pt.Y / H) * 2f - 1f));
                lastMoveTime = t;
            }
        }

        bool lButton = (GetAsyncKeyState(0x01) & 0x8000) != 0;
        if (lButton && !prevLButton)
        {
            blinkT = 0.0f;
            clickPulse = 1.0f;
            glitchPulse = 0.85f;
        }
        prevLButton = lButton;

        float mx = targetMX, my = targetMY;
        if (t - lastMoveTime > 6.0)
        {
            mx = (float)(Math.Sin(t * 0.45) * 0.46 + Math.Cos(t * 0.95) * 0.14);
            my = (float)(Math.Cos(t * 0.36) * 0.28);
        }

        if (t > nextBlink && blinkT < 0f)
        {
            blinkT = 0.0f;
            float jitter = ((float)Math.Sin(t * 1.9) * 0.5f + 0.5f) * (BLINK_INTERVAL * 0.45f);
            nextBlink = (float)t + BLINK_INTERVAL + jitter;
        }

        float manualBlink = 0.0f;
        if (blinkT >= 0f)
        {
            float blinkDur = 0.25f / BLINK_SPEED;
            blinkT += dt;
            if (blinkT < blinkDur)
            {
                float u = blinkT / blinkDur;
                if (u < 0.34f)
                    manualBlink = (float)Math.Sin((u / 0.34) * Math.PI * 0.5);
                else if (u < 0.44f)
                    manualBlink = 1.0f;
                else
                    manualBlink = (float)Math.Sin((1.0 - (u - 0.44) / 0.56) * Math.PI * 0.5);
            }
            else
            {
                blinkT = -1.0f;
            }
        }

        clickPulse = Math.Max(0f, clickPulse - dt * 2.2f);
        glitchPulse = Math.Max(0f, glitchPulse - dt * 3.5f);

        float saccX = (float)(0.005 * Math.Sin(t * 2.1) + 0.0025 * Math.Cos(t * 4.7));
        float saccY = (float)(0.004 * Math.Cos(t * 1.9) + 0.0020 * Math.Sin(t * 4.1));
        float desYaw = Math.Max(-0.62f, Math.Min(0.62f, mx * 0.56f * MOUSE_SENS + saccX));
        float desPitch = Math.Max(-0.46f, Math.Min(0.46f, my * 0.44f * MOUSE_SENS + saccY));

        const float stiff = 72.0f, damp = 15.0f;
        vyaw += ((desYaw - yaw) * stiff - vyaw * damp) * dt;
        vpitch += ((desPitch - pitch) * stiff - vpitch * damp) * dt;
        yaw += vyaw * dt;
        pitch += vpitch * dt;

        float distC = (float)Math.Sqrt(mx * mx + my * my);
        float proximity = Math.Max(0f, Math.Min(1f, 1.0f - distC / 0.85f));
        float threat = Math.Min(1.25f, proximity * 0.85f + clickPulse * 0.9f);

        float desPupil = 1.12f - 0.46f * proximity - 0.25f * clickPulse;
        pupilScale += (desPupil - pupilScale) * Math.Min(1.0f, dt * 10.0f);

        float baseOpen = 0.72f - 0.14f * clickPulse - 0.06f * proximity;
        float lidOpen = Math.Max(0.0f, Math.Min(0.88f, baseOpen * (1.0f - manualBlink)));
        float openFactor = Math.Min(1.0f, lidOpen / 0.30f);

        int bgCol = unchecked((int)0xFF030304);
        for (int i = 0; i < framePixels.Length; i++) framePixels[i] = bgCol;

        Array.Clear(rowShift, 0, rowShift.Length);
        if (glitchPulse > 0.05f)
        {
            uint seed = (uint)((int)(t * 48.0) * 2654435761L);
            int count = (int)(6 + glitchPulse * 18);
            for (int k = 0; k < count; k++)
            {
                seed = seed * 1664525u + 1013904223u;
                int rr = 2 + (int)(seed % (uint)(eyeRows - 4));
                seed = seed * 1664525u + 1013904223u;
                rowShift[rr] = (int)(seed % 41u) - 20;
            }
        }

        float cy = (float)Math.Cos(-yaw), sy = (float)Math.Sin(-yaw);
        float cp = (float)Math.Cos(pitch), sp = (float)Math.Sin(pitch);
        const float irisOuter = 0.34f;
        float pupilR = 0.132f * pupilScale;
        float gazeLidShift = pitch * 0.30f;
        float cornerY = gazeLidShift * 0.22f;
        float invPupilFactor = (1.0f / Math.Max(0.48f, pupilScale) - 1.0f) * 0.52f;
        float blinkPull = (0.72f - lidOpen) * 0.20f;
        int rampLen = RAMP_RAW.Length;

        for (int r = 0; r < eyeRows; r++)
        {
            int py = offY + r * cellH;
            int shC = rowShift[r];
            int rowOff = r * eyeCols;
            float rowBoost = (glitchPulse > 0.05f && shC != 0 && (r % 3 == 0)) ? glitchPulse * 0.45f : 0.0f;

            for (int c = 0; c < eyeCols; c++)
            {
                int sc = shC == 0 ? c : (c - shC + eyeCols) % eyeCols;
                int idx = rowOff + sc;

                float ax = tAx[idx], ay = tAy[idx];
                float tiltX = tTiltX[idx], tiltY = tTiltY[idx];
                float absTiltX = Math.Abs(tiltX);
                float arch = tArch[idx];

                float midShift = gazeLidShift * 0.38f * arch * openFactor;
                float upperY = cornerY + midShift - lidOpen * 0.90f * arch;
                float lowerY = cornerY + midShift + lidOpen * 0.78f * arch;
                bool insideLids = (lidOpen > 0.012f) && (tiltY > upperY) && (tiltY < lowerY) && (absTiltX < 1.46f);

                int toneMode = 0;
                float lum = 0.02f;
                float mixWhite = 0.0f;

                if (insideLids)
                {
                    float nx = tNx[idx], ny = tNy[idx], nz = tNz[idx];
                    float x1 = nx * cy + nz * sy;
                    float z1 = -nx * sy + nz * cy;
                    float y2 = ny * cp - z1 * sp;
                    float z2 = ny * sp + z1 * cp;

                    float proj = 0.54f / Math.Max(0.35f, z2 + 0.50f);
                    float uIris = 0.50f + x1 * proj;
                    float vIris = 0.50f + y2 * proj;
                    float du = uIris - 0.50f, dv = vIris - 0.50f;
                    float rad = (float)Math.Sqrt(du * du + dv * dv);
                    double ang = Math.Atan2(dv, du);

                    if (rad >= irisOuter)
                    {
                        float mv = (float)Math.Abs(Math.Sin(ang * 15.0 + Math.Sin(rad * 24.0) * 2.3));
                        float micv = (float)Math.Abs(Math.Sin(ang * 31.0 - Math.Cos(rad * 36.0) * 1.9));
                        float veins = Math.Min(1.0f, (Pow10(mv) + 0.55f * Pow12(micv)) * Smoothstep(irisOuter, irisOuter + 0.18f, rad));

                        float splat = HashNoise(uIris * 28.0f, vIris * 28.0f, 3.1f);
                        bool scratch = (Math.Abs(Math.Sin(vIris * 120.0 + Math.Cos(uIris * 18.0))) > 0.965) && (splat > 0.60f);
                        if (splat > 0.88f || scratch)
                        {
                            lum = 0.02f;
                        }
                        else
                        {
                            float sh = Math.Max(0.18f, Math.Min(0.88f, 0.86f - (rad - irisOuter) * 1.18f - 0.22f * (1.0f - nz)));
                            if (veins > 0.26f)
                            {
                                toneMode = 1;
                                lum = Math.Min(0.85f, sh * 0.80f + veins * 0.32f);
                            }
                            else if (veins > 0.14f)
                            {
                                toneMode = 2;
                                lum = sh * 0.90f;
                                mixWhite = Math.Max(0.0f, 1.0f - veins * 2.4f);
                            }
                            else
                            {
                                toneMode = 0;
                                lum = sh;
                            }
                        }
                    }
                    else if (rad < pupilR)
                    {
                        lum = 0.01f;
                    }
                    else
                    {
                        float warpZ = Smoothstep(irisOuter, 0.06f, rad);
                        float radW = rad * (1.0f + warpZ * invPupilFactor);
                        float sr, sg, sb;
                        SampleTexBilinear(0.50f + (float)Math.Cos(ang) * radW, 0.50f + (float)Math.Sin(ang) * radW, out sr, out sg, out sb);
                        float refLum = 0.30f * sr + 0.59f * sg + 0.11f * sb;

                        float sh1 = (float)Math.Abs(Math.Sin(ang * 7.0 + 0.35));
                        float sh2 = (float)Math.Abs(Math.Cos(ang * 15.0 - 0.8));
                        float sh3 = (float)Math.Abs(Math.Sin(ang * 29.0 + rad * 24.0));
                        float sh4 = (float)Math.Abs(Math.Cos(ang * 54.0 - rad * 18.0));
                        float shard = Pow11(sh1) * 0.82f + Pow14(sh2) * 0.68f + Pow7(sh3) * 0.52f + Pow9(sh4) * 0.32f;

                        float dCol = rad - (pupilR + 0.045f);
                        float collarette = (float)Math.Exp(-(dCol * dCol) / 0.00055) * (0.45f + 0.55f * (float)Math.Sin(ang * 22.0 + rad * 40.0));

                        float dRim = rad - (irisOuter - 0.052f);
                        float rimF = (float)Math.Exp(-(dRim * dRim) / 0.0018) * (0.45f + 0.85f * HashNoise((float)ang * 6.0f, rad * 26.0f, 1.7f));

                        float iWhite = Math.Min(1.0f, (refLum > 0.39f ? 0.90f : 0.0f) + shard * 0.78f + rimF * 0.85f + collarette * 0.40f);
                        float sp1 = (float)Math.Abs(Math.Sin(ang * 9.0 + 0.25));
                        float sp2 = (float)Math.Abs(Math.Cos(ang * 17.0 - 0.6));
                        float spokes = Pow6(sp1) * 0.72f + Pow8(sp2) * 0.45f;
                        float innerSpokeMask = Smoothstep(irisOuter - 0.02f, pupilR + 0.03f, rad);
                        float iFib = 0.36f + 0.64f * (float)Math.Abs(Math.Sin(ang * 42.0 + Math.Sin(rad * 34.0) * 1.8));
                        float iAcc = Math.Min(0.95f, (0.38f + 0.48f * sr + 0.32f * iFib + spokes * innerSpokeMask * 0.55f) * (1.0f + 0.28f * threat));

                        if (iWhite >= 0.62f && (spokes * innerSpokeMask < 0.46f))
                        {
                            toneMode = 0;
                            lum = Math.Min(0.94f, 0.55f + iWhite * 0.38f);
                        }
                        else if (iWhite > 0.36f && (spokes * innerSpokeMask < 0.52f))
                        {
                            toneMode = 2;
                            lum = Math.Max(iAcc, iWhite * 0.88f);
                            mixWhite = Math.Min(1.0f, (iWhite - 0.28f) * 1.35f);
                        }
                        else
                        {
                            toneMode = 1;
                            lum = iAcc * 0.86f;
                        }

                        if (rad >= irisOuter - 0.030f)
                        {
                            lum *= 0.20f;
                            toneMode = 1;
                        }
                    }

                    float s1dx = ax + 0.18f - yaw * 0.45f, s1dy = ay + 0.16f - pitch * 0.45f;
                    float s2dx = ax - 0.24f - yaw * 0.35f, s2dy = ay - 0.12f - pitch * 0.35f;
                    float glint = Math.Min(1.0f,
                        (float)Math.Exp(-(s1dx * s1dx + s1dy * s1dy) / 0.0040) +
                        0.88f * (float)Math.Exp(-(s2dx * s2dx + s2dy * s2dy) / 0.0016)
                    );
                    if (glint > 0.28f)
                    {
                        toneMode = 0;
                        lum = Math.Min(1.0f, Math.Max(lum, glint * 1.05f));
                    }

                    float lidSh = Smoothstep(0.0f, 0.14f, tiltY - upperY) * Smoothstep(0.0f, 0.06f, lowerY - tiltY);
                    lum *= 0.26f + 0.74f * lidSh;
                }
                else
                {
                    bool inkBlack = false;
                    if (absTiltX < 1.48f)
                    {
                        float rimScale = 0.65f + 0.35f * arch;
                        if (Math.Abs(tiltY - upperY) < 0.042f * rimScale || Math.Abs(tiltY - lowerY) < 0.032f * rimScale)
                            inkBlack = true;
                        else if (tiltY <= upperY + 0.04f && tiltY > upperY - 0.38f * (0.35f + 0.65f * arch) && absTiltX < 1.42f)
                        {
                            if (tLashU[idx] > 0.28f + (upperY - tiltY) * 1.95f) inkBlack = true;
                        }
                        else if (tiltY >= lowerY - 0.03f && tiltY < lowerY + 0.30f * (0.35f + 0.65f * arch) && absTiltX < 1.40f)
                        {
                            if (tLashL[idx] > 0.38f + (tiltY - lowerY) * 2.25f) inkBlack = true;
                        }
                    }

                    if (!inkBlack)
                    {
                        float vig = tVignette[idx];
                        float nearEye = Smoothstep(2.45f, 1.35f, Math.Abs(ax)) * Smoothstep(1.85f, 0.95f, Math.Abs(ay));
                        float sLum = 0.0f;
                        if (nearEye > 0.01f)
                        {
                            float midLid = (upperY + lowerY) * 0.5f;
                            float pullSign = (float)Math.Tanh((tiltY - midLid) * 8.0);
                            float vShift = blinkPull * pullSign * tPullMask[idx];
                            float sr, sg, sb;
                            SampleTexBilinear(
                                Math.Max(0.02f, Math.Min(0.98f, 0.50f + ax * 0.30f)),
                                Math.Max(0.02f, Math.Min(0.98f, 0.50f + ay * 0.40f + vShift)),
                                out sr, out sg, out sb
                            );
                            float refSkin = 0.35f * sr + 0.50f * sg + 0.35f * tSkinN[idx];
                            float outerSkin = tSkinN[idx] * 0.54f;
                            sLum = Math.Min(1.0f, (refSkin * nearEye + outerSkin * (1.0f - nearEye)) * vig);
                        }
                        else
                        {
                            sLum = Math.Min(1.0f, tSkinN[idx] * 0.52f * vig);
                        }

                        if (sLum > 0.63f)
                        {
                            toneMode = 0;
                            lum = 0.86f * vig;
                        }
                        else if (sLum > 0.27f)
                        {
                            toneMode = 1;
                            lum = Math.Max(0.16f, Math.Min(0.62f, sLum * 0.76f * (1.0f + 0.16f * threat)));
                        }
                    }
                }

                if (rowBoost > 0f)
                {
                    lum = Math.Min(1.0f, lum + rowBoost);
                    if (toneMode == 0) { toneMode = 2; mixWhite = 0.55f; }
                }

                float density = Math.Max(0f, Math.Min(1f, lum + grain[idx] * 0.62f));
                if (density <= 0.10f) continue;

                int chIdx = (int)(density * (rampLen - 1));
                if (chIdx <= 0) continue;
                if (chIdx >= rampLen) chIdx = rampLen - 1;

                int palIdx = 0;
                if (toneMode == 0)
                {
                    palIdx = Math.Max(0, Math.Min(PAL_GRAY - 1, (int)(lum * (PAL_GRAY - 1))));
                }
                else if (toneMode == 1 || lum < 0.48f)
                {
                    palIdx = PAL_GRAY + Math.Max(0, Math.Min(PAL_ACC - 1, (int)(lum * (PAL_ACC - 1))));
                }
                else
                {
                    float effMix = mixWhite * Math.Min(1.0f, (lum - 0.35f) / 0.65f);
                    palIdx = PAL_GRAY + PAL_ACC + Math.Max(0, Math.Min(PAL_MIX - 1, (int)(effMix * (PAL_MIX - 1))));
                }

                int srcX = chIdx * cellW;
                int srcY = palIdx * cellH;
                int dstX = offX + c * cellW;
                int dstY = py;

                for (int gy = 0; gy < cellH; gy++)
                {
                    int sOffset = (srcY + gy) * atlasStride + srcX;
                    int dOffset = (dstY + gy) * W + dstX;
                    Buffer.BlockCopy(atlasPixels, sOffset * 4, framePixels, dOffset * 4, cellW * 4);
                }
            }
        }

        BitmapData fbd = frameBuffer.LockBits(new Rectangle(0, 0, W, H), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
        Marshal.Copy(framePixels, 0, fbd.Scan0, framePixels.Length);
        frameBuffer.UnlockBits(fbd);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (frameBuffer != null)
        {
            e.Graphics.DrawImageUnscaled(frameBuffer, 0, 0);
        }
    }

    static IntPtr GetWallpaperLayer()
    {
        IntPtr progman = FindWindow("Progman", null);
        IntPtr result;
        SendMessageTimeout(progman, 0x052C, new IntPtr(0xD), new IntPtr(0x1), 0, 1000, out result);

        IntPtr workerw = FindWindowEx(progman, IntPtr.Zero, "WorkerW", null);
        if (workerw != IntPtr.Zero) return workerw;

        EnumWindows((tophandle, topparamhandle) =>
        {
            IntPtr p = FindWindowEx(tophandle, IntPtr.Zero, "SHELLDLL_DefView", null);
            if (p != IntPtr.Zero)
            {
                workerw = FindWindowEx(IntPtr.Zero, tophandle, "WorkerW", null);
            }
            return true;
        }, IntPtr.Zero);

        return workerw != IntPtr.Zero ? workerw : progman;
    }

    [STAThread]
    static void Main()
    {
        SetProcessDPIAware();
        CrimsonEyeNativeWallpaper form = new CrimsonEyeNativeWallpaper();
        form.Show();
        SetParent(form.Handle, GetWallpaperLayer());
        Application.Run(form);
    }
}
