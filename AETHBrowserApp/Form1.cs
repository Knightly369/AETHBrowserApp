using System;
using System.Drawing;
using System.Drawing.Drawing2D; // 用於圓角
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Linq;
using System.Text;
using System.Media; // 用於音效
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using System.Text.RegularExpressions; // 用於解析 Markdown

// 引入外部套件
using YoutubeExplode;
using YoutubeExplode.Videos.ClosedCaptions;
using OpenAI.Chat;

namespace AETHBrowserApp
{
    public partial class Form1 : Form
    {
        // --- 核心元件 ---
        private WebView2 webView;
        private Panel topPanel;

        // 使用 SplitContainer 讓側邊欄可以調整大小
        private SplitContainer mainSplitter;
        private Panel sidePanelContent;

        // 導航按鈕
        private Button btnBack, btnForward, btnRefresh, btnStop, btnGo;
        private TextBox txtAddress;

        // 設定相關按鈕
        private Button btnConfigApi;
        private Button btnConfigPrompt; // 新增：Prompt 設定按鈕

        // 資料變數
        private string openAiKey = "";
        // 預設的 Prompt (可以被修改)
        private string customSystemPrompt = @"You are an expert summarizer. Analyze this transcript and return a structured summary exactly like this:

# Overview
[A concise paragraph summarizing the main topic.]

# Key Takeaways
* **[Concept Name]:** [Explanation]
* **[Concept Name]:** [Explanation]
* **[Concept Name]:** [Explanation]

(Use bolding for key terms. Keep it professional and clean.)";

        // AI 輸出顯示區
        private RichTextBox rtbSummary;
        private Button btnAnalyze;
        private Button btnCopy;
        private Label lblStatus;

        // 邏輯
        private YoutubeClient ytClient;
        private string m_homePage = "https://www.youtube.com";

        // --- 賽博朋克配色 ---
        Color cyberDarkBg = Color.FromArgb(20, 20, 30);
        Color cyberPanelBg = Color.FromArgb(35, 35, 50);
        Color neonOrange = Color.FromArgb(255, 165, 0);
        Color neonPurple = Color.FromArgb(180, 60, 250);
        Color neonBlue = Color.FromArgb(0, 255, 255);
        Color neonPink = Color.FromArgb(255, 105, 180); // 新增粉色給 Prompt 按鈕
        Color neonGreen = Color.FromArgb(50, 205, 50);
        Color neonTextLight = Color.Cyan;

        public Form1()
        {
            InitializeComponent();
            ytClient = new YoutubeClient();

            // 1. 建構介面
            BuildInterface();

            // 2. 初始化
            InitializeBrowser();
        }

        // --- 介面建構 ---
        private void BuildInterface()
        {
            this.Size = new Size(1600, 900);
            this.Text = "AETH Browser // AI Core";
            this.BackColor = cyberDarkBg;
            this.ForeColor = Color.White;

            // A. 頂部工具列
            topPanel = new Panel();
            topPanel.Height = 80;
            topPanel.Dock = DockStyle.Top;
            topPanel.BackColor = cyberPanelBg;
            topPanel.Padding = new Padding(15);
            this.Controls.Add(topPanel);

            // B. 主分割視窗
            mainSplitter = new SplitContainer();
            mainSplitter.Dock = DockStyle.Fill;
            mainSplitter.Orientation = Orientation.Vertical;
            mainSplitter.SplitterWidth = 8;
            mainSplitter.BackColor = cyberDarkBg;
            mainSplitter.SplitterDistance = this.ClientSize.Width - 450;
            this.Controls.Add(mainSplitter);

            // --- 填充頂部工具列 ---
            int currentX = 15;

            // 1. 導航按鈕
            btnBack = CreateBtn("<", currentX, 15, 60, neonPurple);
            btnBack.Click += (s, e) => { if (webView.CoreWebView2?.CanGoBack ?? false) webView.CoreWebView2.GoBack(); };
            topPanel.Controls.Add(btnBack); currentX += 70;

            btnForward = CreateBtn(">", currentX, 15, 60, neonPurple);
            btnForward.Click += (s, e) => { if (webView.CoreWebView2?.CanGoForward ?? false) webView.CoreWebView2.GoForward(); };
            topPanel.Controls.Add(btnForward); currentX += 70;

            btnRefresh = CreateBtn("⟳", currentX, 15, 60, neonPurple);
            btnRefresh.Click += (s, e) => webView.CoreWebView2?.Reload();
            topPanel.Controls.Add(btnRefresh); currentX += 70;

            // 2. API 設定按鈕
            btnConfigApi = CreateBtn("API KEY ⚙", currentX, 15, 110, neonBlue);
            btnConfigApi.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
            btnConfigApi.Click += BtnConfigApi_Click;
            topPanel.Controls.Add(btnConfigApi);
            currentX += 120;

            // 3. Prompt 設定按鈕 (新增功能)
            btnConfigPrompt = CreateBtn("PROMPT ✎", currentX, 15, 110, neonPink);
            btnConfigPrompt.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
            btnConfigPrompt.Click += BtnConfigPrompt_Click; // 綁定新事件
            topPanel.Controls.Add(btnConfigPrompt);
            currentX += 120;

            // 4. Go 按鈕
            int goBtnWidth = 100;
            btnGo = CreateBtn("► GO!", this.ClientSize.Width - goBtnWidth - 30, 15, goBtnWidth, neonOrange);
            btnGo.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnGo.Click += BtnGo_Click;
            topPanel.Controls.Add(btnGo);

            // 5. 網址列
            txtAddress = new TextBox();
            txtAddress.Location = new Point(currentX, 20);
            txtAddress.Width = (this.ClientSize.Width - goBtnWidth - 50) - currentX - 20;
            txtAddress.Height = 40;
            txtAddress.Font = new Font("Segoe UI Semibold", 14F);
            txtAddress.BackColor = Color.FromArgb(10, 10, 20);
            txtAddress.ForeColor = neonTextLight;
            txtAddress.BorderStyle = BorderStyle.FixedSingle;
            txtAddress.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            txtAddress.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { BtnGo_Click(s, e); e.SuppressKeyPress = true; } };
            topPanel.Controls.Add(txtAddress);

            // --- 填充右側 AI 面板 ---
            BuildSidePanel(mainSplitter.Panel2);

            // --- 填充左側瀏覽器 ---
            webView = new WebView2();
            webView.Dock = DockStyle.Fill;
            webView.DefaultBackgroundColor = cyberDarkBg;
            mainSplitter.Panel1.Controls.Add(webView);
        }

        private void BuildSidePanel(Panel container)
        {
            container.BackColor = Color.FromArgb(245, 247, 250);
            container.Padding = new Padding(15);

            // 標題容器
            Panel headerPanel = new Panel { Dock = DockStyle.Top, Height = 100, BackColor = Color.Transparent };
            container.Controls.Add(headerPanel);

            // AI 標題
            Label lblTitle = new Label { Text = "AI Summary", Location = new Point(0, 0), AutoSize = true, Font = new Font("Segoe UI", 16, FontStyle.Bold), ForeColor = Color.DarkSlateBlue };
            headerPanel.Controls.Add(lblTitle);

            // 狀態文字
            lblStatus = new Label { Text = "Ready to analyze.", Location = new Point(5, 30), AutoSize = true, Font = new Font("Segoe UI", 9), ForeColor = Color.Gray };
            headerPanel.Controls.Add(lblStatus);

            // 分析按鈕
            btnAnalyze = CreateBtn("⚡ ANALYZE VIDEO", 0, 55, 180, neonBlue);
            btnAnalyze.Height = 35;
            btnAnalyze.Click += BtnAnalyze_Click;
            headerPanel.Controls.Add(btnAnalyze);

            // 複製按鈕
            btnCopy = CreateBtn("📋 COPY TEXT", 190, 55, 120, Color.LightGray);
            btnCopy.Height = 35;
            btnCopy.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
            btnCopy.Click += BtnCopy_Click;
            headerPanel.Controls.Add(btnCopy);

            // 摘要顯示區
            rtbSummary = new RichTextBox();
            rtbSummary.Dock = DockStyle.Fill;
            rtbSummary.BackColor = Color.White;
            rtbSummary.ForeColor = Color.FromArgb(30, 30, 30);
            rtbSummary.Font = new Font("Segoe UI", 11F);
            rtbSummary.BorderStyle = BorderStyle.None;
            rtbSummary.Padding = new Padding(10);
            rtbSummary.ReadOnly = true;
            rtbSummary.ScrollBars = RichTextBoxScrollBars.Vertical;
            container.Controls.Add(rtbSummary);
        }

        // --- 功能：API 設定彈窗 ---
        private void BtnConfigApi_Click(object sender, EventArgs e)
        {
            Form apiForm = new Form();
            apiForm.Text = "Configure API";
            apiForm.Size = new Size(500, 300);
            apiForm.StartPosition = FormStartPosition.CenterParent;
            apiForm.FormBorderStyle = FormBorderStyle.FixedDialog;
            apiForm.MaximizeBox = false; apiForm.MinimizeBox = false;
            apiForm.BackColor = Color.White;

            Label lblHeader = new Label { Text = "Setup Activation Code", Location = new Point(30, 30), AutoSize = true, Font = new Font("Segoe UI", 14, FontStyle.Bold), ForeColor = Color.DarkSlateGray };
            apiForm.Controls.Add(lblHeader);

            Label lblInput = new Label { Text = "OpenAI API Key:", Location = new Point(30, 80), AutoSize = true, Font = new Font("Segoe UI", 10), ForeColor = Color.Gray };
            apiForm.Controls.Add(lblInput);

            TextBox txtKeyInput = new TextBox { Location = new Point(30, 110), Width = 420, Height = 35, Font = new Font("Segoe UI", 12), BorderStyle = BorderStyle.FixedSingle };
            txtKeyInput.Text = openAiKey;
            txtKeyInput.PasswordChar = '•';
            apiForm.Controls.Add(txtKeyInput);

            Button btnSave = new Button { Text = "Continue", Location = new Point(330, 180), Size = new Size(120, 40), FlatStyle = FlatStyle.Flat, BackColor = Color.Teal, ForeColor = Color.White, Cursor = Cursors.Hand };
            btnSave.FlatAppearance.BorderSize = 0;
            btnSave.Click += (s, args) => {
                openAiKey = txtKeyInput.Text.Trim();
                if (!string.IsNullOrEmpty(openAiKey))
                {
                    btnConfigApi.Text = "API KEY: OK";
                    btnConfigApi.ForeColor = neonBlue;
                    apiForm.Close();
                }
                else
                {
                    MessageBox.Show("Please enter a valid key.");
                }
            };
            apiForm.Controls.Add(btnSave);
            apiForm.ShowDialog();
        }

        // --- 功能：Prompt 設定彈窗 (新增功能) ---
        private void BtnConfigPrompt_Click(object sender, EventArgs e)
        {
            Form promptForm = new Form();
            promptForm.Text = "Customize AI Prompt";
            promptForm.Size = new Size(600, 500); // 比 API 視窗大，因為文字多
            promptForm.StartPosition = FormStartPosition.CenterParent;
            promptForm.FormBorderStyle = FormBorderStyle.FixedDialog;
            promptForm.MaximizeBox = false; promptForm.MinimizeBox = false;
            promptForm.BackColor = Color.White;

            Label lblHeader = new Label { Text = "Customize System Prompt", Location = new Point(30, 20), AutoSize = true, Font = new Font("Segoe UI", 14, FontStyle.Bold), ForeColor = Color.DarkSlateGray };
            promptForm.Controls.Add(lblHeader);

            Label lblInput = new Label { Text = "Define how the AI should analyze the video:", Location = new Point(30, 60), AutoSize = true, Font = new Font("Segoe UI", 10), ForeColor = Color.Gray };
            promptForm.Controls.Add(lblInput);

            // 多行輸入框
            TextBox txtPromptInput = new TextBox
            {
                Location = new Point(30, 90),
                Width = 525,
                Height = 300,
                Font = new Font("Consolas", 10), // 使用等寬字體方便編輯指令
                BorderStyle = BorderStyle.FixedSingle,
                Multiline = true, // 允許多行
                ScrollBars = ScrollBars.Vertical
            };
            txtPromptInput.Text = customSystemPrompt; // 載入目前的 Prompt
            promptForm.Controls.Add(txtPromptInput);

            Button btnSave = new Button { Text = "Save Prompt", Location = new Point(435, 400), Size = new Size(120, 40), FlatStyle = FlatStyle.Flat, BackColor = Color.HotPink, ForeColor = Color.White, Cursor = Cursors.Hand };
            btnSave.FlatAppearance.BorderSize = 0;
            btnSave.Click += (s, args) => {
                customSystemPrompt = txtPromptInput.Text.Trim();
                // 視覺回饋
                btnConfigPrompt.Text = "PROMPT: SET";
                promptForm.Close();
            };
            promptForm.Controls.Add(btnSave);
            promptForm.ShowDialog();
        }

        // --- 功能：AI 分析 ---
        private async void BtnAnalyze_Click(object sender, EventArgs e)
        {
            if (string.IsNullOrEmpty(openAiKey))
            {
                MessageBox.Show("請先點擊上方 [API KEY] 設定金鑰。");
                BtnConfigApi_Click(sender, e);
                return;
            }

            try
            {
                lblStatus.Text = ">> Extracting Captions...";
                lblStatus.ForeColor = Color.DarkOrange;
                rtbSummary.Text = "Loading transcript...";

                string url = webView.Source.ToString();
                var videoId = YoutubeExplode.Videos.VideoId.Parse(url);

                var manifest = await ytClient.Videos.ClosedCaptions.GetManifestAsync(videoId);
                var trackInfo = manifest.GetByLanguage("en") ?? manifest.Tracks.FirstOrDefault();

                if (trackInfo == null)
                {
                    lblStatus.Text = "No Captions Found.";
                    rtbSummary.Text = "Error: This video has no subtitles available for analysis.";
                    return;
                }

                var track = await ytClient.Videos.ClosedCaptions.GetAsync(trackInfo);

                // 取前 500 句以節省 Token
                StringBuilder sb = new StringBuilder();
                foreach (var c in track.Captions.Take(500)) sb.Append(c.Text + " ");

                lblStatus.Text = ">> Generating Analysis...";
                await CallGPT(sb.ToString());
            }
            catch (Exception ex)
            {
                lblStatus.Text = "Error.";
                MessageBox.Show("Analysis Error: " + ex.Message);
            }
        }

        private async Task CallGPT(string transcript)
        {
            try
            {
                ChatClient client = new ChatClient("gpt-4o", openAiKey);

                // 使用自定義的 Prompt 加上字幕內容
                string fullPrompt = customSystemPrompt + "\n\nTranscript: " + transcript;

                ChatCompletion completion = await client.CompleteChatAsync(fullPrompt);
                string responseText = completion.Content[0].Text;

                this.Invoke((MethodInvoker)delegate {
                    lblStatus.Text = "Analysis Complete";
                    lblStatus.ForeColor = Color.Green;
                    RenderFormattedText(responseText);
                });
            }
            catch (Exception ex)
            {
                this.Invoke((MethodInvoker)delegate { rtbSummary.Text = "AI Error: " + ex.Message; });
            }
        }

        // --- 功能：複製文字 ---
        private void BtnCopy_Click(object sender, EventArgs e)
        {
            if (!string.IsNullOrEmpty(rtbSummary.Text))
            {
                Clipboard.SetText(rtbSummary.Text);
                btnCopy.Text = "COPIED! ✔";
                btnCopy.BackColor = neonGreen;

                Task.Delay(1500).ContinueWith(_ => {
                    this.Invoke((MethodInvoker)delegate {
                        btnCopy.Text = "📋 COPY TEXT";
                        btnCopy.BackColor = Color.LightGray;
                    });
                });
            }
        }

        // --- 渲染器：Markdown 轉 RichText ---
        private void RenderFormattedText(string text)
        {
            rtbSummary.Clear();
            string[] lines = text.Split(new[] { "\n" }, StringSplitOptions.None);

            foreach (var line in lines)
            {
                if (line.StartsWith("#")) // 標題
                {
                    rtbSummary.SelectionFont = new Font("Segoe UI", 14, FontStyle.Bold);
                    rtbSummary.SelectionColor = Color.Black;
                    rtbSummary.AppendText(line.Replace("#", "").Trim() + "\n\n");
                }
                else if (line.Trim().StartsWith("*") || line.Trim().StartsWith("-")) // 列表
                {
                    rtbSummary.SelectionFont = new Font("Segoe UI", 11, FontStyle.Regular);
                    rtbSummary.SelectionColor = Color.FromArgb(50, 50, 50);
                    rtbSummary.SelectionBullet = true;
                    ParseAndAppendBold(line.TrimStart('*', '-', ' '));
                    rtbSummary.AppendText("\n");
                    rtbSummary.SelectionBullet = false;
                }
                else // 普通內文
                {
                    rtbSummary.SelectionFont = new Font("Segoe UI", 11, FontStyle.Regular);
                    rtbSummary.SelectionColor = Color.FromArgb(60, 60, 60);
                    ParseAndAppendBold(line);
                    rtbSummary.AppendText("\n");
                }
            }
        }

        // 輔助：解析粗體
        private void ParseAndAppendBold(string text)
        {
            var parts = Regex.Split(text, @"(\*\*.*?\*\*)");
            foreach (var part in parts)
            {
                if (part.StartsWith("**") && part.EndsWith("**"))
                {
                    rtbSummary.SelectionFont = new Font("Segoe UI", 11, FontStyle.Bold);
                    rtbSummary.SelectionColor = Color.Black;
                    rtbSummary.AppendText(part.Replace("**", ""));
                }
                else
                {
                    rtbSummary.SelectionFont = new Font("Segoe UI", 11, FontStyle.Regular);
                    rtbSummary.SelectionColor = Color.FromArgb(60, 60, 60);
                    rtbSummary.AppendText(part);
                }
            }
        }

        // --- Helper ---
        private Button CreateBtn(string text, int x, int y, int w, Color color)
        {
            Button btn = new Button();
            btn.Text = text;
            btn.Location = new Point(x, y);
            btn.Size = new Size(w, 45);
            btn.FlatStyle = FlatStyle.Flat;
            btn.BackColor = color;
            btn.ForeColor = Color.Black;
            btn.FlatAppearance.BorderSize = 0;
            btn.Font = new Font("Segoe UI Black", 9F, FontStyle.Bold);
            btn.Cursor = Cursors.Hand;
            return btn;
        }

        // --- 核心修正：加入瀏覽器初始化設定以防止彈窗 ---
        private async void InitializeBrowser()
        {
            await webView.EnsureCoreWebView2Async(null);

            // 【關鍵修正】攔截所有 "開新視窗" 的請求
            // 將其強制在目前的 WebView 中開啟，避免彈出新的視窗
            webView.CoreWebView2.NewWindowRequested += (sender, args) =>
            {
                args.Handled = true; // 阻止預設行為 (彈窗)
                webView.CoreWebView2.Navigate(args.Uri); // 在當前視窗導航
            };

            webView.CoreWebView2.Navigate(m_homePage);
        }

        private void BtnGo_Click(object sender, EventArgs e)
        {
            try { SystemSounds.Beep.Play(); } catch { }
            string url = txtAddress.Text.Trim();
            if (string.IsNullOrWhiteSpace(url)) return;
            if (!url.StartsWith("http")) url = "https://" + url;
            txtAddress.Text = url;
            webView.CoreWebView2?.Navigate(url);
        }
    }
}