using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using static ArcadeLayout;

public class ArcadeUI : MonoBehaviour
{
    private enum Screen { Login, Menu, Multiplayer, Connecting, Match, Result, Leaderboard }
    private enum Mode { Solo, Host, Join }

    [SerializeField] private string backendBaseUrl = "http://127.0.0.1:5000";

    private static string token;
    private static string username;
    private static int accountId;
    private static string nextMenuMessage;
    private static readonly Dictionary<int, int> soloBests = new();

    [SerializeField] private NetworkManager network;
    private GameManager game;
    private Mode mode;
    private Screen page;
    private RectTransform root;
    private RectTransform screen;
    private RectTransform boardRows;
    private TMP_InputField usernameInput;
    private TMP_InputField passwordInput;
    private TextMeshProUGUI message;
    private TextMeshProUGUI stats;
    private TextMeshProUGUI wave;
    private TextMeshProUGUI weapon;
    private TextMeshProUGUI countdown;
    private TextMeshProUGUI highScore;
    private Button primary;
    private Button secondary;
    private Button retry;
    private Button refresh;
    private int generation;
    private bool resetting;
    private bool busy;
    private bool saveBusy;
    private bool highScoreLoaded;
    private bool approvalPending;
    private int guestAccount;
    private string matchId;
    private GameManager.SaveStatus shownSaveState;
    private double connectionDeadline;

    private string BaseUrl
    {
        get
        {
            string value = Environment.GetEnvironmentVariable("ARCADE_API_URL");
            return string.IsNullOrWhiteSpace(value) ? backendBaseUrl : value;
        }
    }

    private void Awake()
    {
        foreach (Transform child in transform) child.gameObject.SetActive(false);
        root = Fill(transform, "Plane Arcade interface");
        var scaler = GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(960, 600);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
        if (Camera.main != null) Camera.main.backgroundColor = Ink;
    }

    private void Start()
    {
        game = GameManager.Instance;
        if (string.IsNullOrEmpty(token)) Login(nextMenuMessage);
        else Menu(nextMenuMessage);
        nextMenuMessage = null;
    }

    private void OnDestroy()
    {
        if (network == null || !network.gameObject.activeInHierarchy) return;
        network.OnClientConnectedCallback -= Connected;
        network.OnClientDisconnectCallback -= Disconnected;
        network.ConnectionApprovalCallback = null;
    }

    private void Update()
    {
        if (resetting) return;
        if (page == Screen.Login && UnityEngine.Input.GetKeyDown(KeyCode.Tab))
        {
            Select(EventSystem.current?.currentSelectedGameObject == usernameInput.gameObject
                ? passwordInput.gameObject : usernameInput.gameObject);
        }
        if (page == Screen.Connecting && Time.realtimeSinceStartupAsDouble > connectionDeadline)
            EndSession("Connection timed out. Try Host or Join again.");
        if (page != Screen.Match && page != Screen.Result || game == null || !game.IsSpawned) return;

        var state = game.gameState.Value;
        if (mode == Mode.Host && guestAccount != 0 && state == GameManager.State.WaitingForPlayers &&
            Time.realtimeSinceStartupAsDouble > connectionDeadline)
        {
            EndSession("Teammate did not finish connecting. Host a new match.");
            return;
        }
        if (state == GameManager.State.Cancelled)
        {
            EndSession("Teammate disconnected. No result was saved.");
            return;
        }
        if (state == GameManager.State.GameOver)
        {
            if (page != Screen.Result) ResultScreen();
            UpdateResult();
            return;
        }

        var local = network.LocalClient?.PlayerObject;
        if (local != null && local.TryGetComponent<PlayerController>(out var player))
        {
            int score = ScoreManager.Instance.currentScore.Value;
            stats.SetText(username + "   /   HP {0}   /   LIVES {1}", player.health.Value, player.Lives.Value);
            var spawner = EnemySpawner.Instance;
            if (game.Solo.Value)
                wave.SetText("SCORE {0}   /   WAVE {1}/{2}", score, spawner.Spawned.Value, spawner.Total.Value);
            else
                wave.SetText("HOST {0}   /   CLIENT {1}\nWAVE {2}/{3}", ScoreManager.Instance.HostScore.Value,
                    ScoreManager.Instance.ClientScore.Value, spawner.Spawned.Value, spawner.Total.Value);
            int cooldown = Mathf.CeilToInt((float)(player.SpecialReadyAt.Value - network.ServerTime.Time));
            weapon.text = player.health.Value == 0 ? (player.Lives.Value > 0 ? "Respawning…" : "Watching teammate") :
                cooldown > 0 ? "RMB SPECIAL  " + cooldown + "s" : "RMB SPECIAL READY";
        }
        string label = state == GameManager.State.WaitingForPlayers ? "Waiting for Teammate" :
            state == GameManager.State.Countdown ? game.Countdown.Value.ToString() : "";
        if (countdown.text != label)
        {
            countdown.text = label;
            countdown.transform.localScale = Vector3.one * 1.18f;
        }
        countdown.transform.localScale = Vector3.Lerp(countdown.transform.localScale, Vector3.one,
            Time.unscaledDeltaTime * 14);
    }

    private void Show(Screen next)
    {
        generation++;
        page = next;
        busy = false;
        if (screen != null)
        {
            screen.gameObject.SetActive(false);
            Destroy(screen.gameObject);
        }
        screen = Fill(root, next.ToString());
        primary = secondary = retry = refresh = null;
        var fade = screen.gameObject.AddComponent<CanvasGroup>();
        StartCoroutine(Fade(fade));
    }

    private static IEnumerator Fade(CanvasGroup fade)
    {
        for (float elapsed = 0; elapsed < .15f && fade != null; elapsed += Time.unscaledDeltaTime)
        {
            fade.alpha = Mathf.Lerp(.25f, 1f, elapsed / .15f);
            yield return null;
        }
        if (fade != null) fade.alpha = 1f;
    }

    private RectTransform Panel(string title, string subtitle, float height = 492, float width = 568)
    {
        Surface(screen, new Color32(27, 32, 27, 211), true);
        var panel = Rect(screen, "Panel", new Vector2(.5f, .5f), new Vector2(.5f, .5f));
        panel.sizeDelta = new Vector2(width, height);
        PaperSurface(panel, Paper, true);
        var stripe = Rect(panel, "Accent", new Vector2(0, 1), Vector2.one);
        stripe.offsetMin = new Vector2(0, -4);
        Surface(stripe, Moss);
        var heading = Text(Box(panel, "Title", 0, 31, width - 68, 61), title, 49, Ink, bold: true);
        UseDisplayFont(heading);
        Text(Box(panel, "Subtitle", 0, 94, width - 68, 31), subtitle, 19, Muted);
        return panel;
    }

    private static void Select(GameObject target)
    {
        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(target);
    }

    private void Login(string notice = null)
    {
        Show(Screen.Login);
        var panel = Panel("Air Bullets", "Sign in to keep your co-op record.");
        usernameInput = ArcadeLayout.Input(panel, "Username", 143, false);
        passwordInput = ArcadeLayout.Input(panel, "Password", 225, true);
        primary = Action(panel, "Log In", -109, 320, 206, () => SignIn(false), true);
        secondary = Action(panel, "Register", 109, 320, 206, () => SignIn(true));
        message = Text(Box(panel, "Feedback", 0, 384, 424, 72), notice ?? "", 17, Red,
            TextAlignmentOptions.TopLeft);
        passwordInput.onSubmit.AddListener(_ => SignIn(false));
        Select(usernameInput.gameObject);
    }

    private void SignIn(bool register)
    {
        if (busy) return;
        var name = usernameInput.text.Trim();
        var password = passwordInput.text;
        if (!System.Text.RegularExpressions.Regex.IsMatch(name.ToLowerInvariant(), "^[a-z0-9_-]{3,24}$") || password.Length < 8 || password.Length > 128)
        {
            message.text = "Username: 3–24 letters, numbers, _ or -. Password: 8–128 characters.";
            return;
        }
        busy = true;
        primary.interactable = secondary.interactable = false;
        message.text = register ? "Creating account…" : "Signing in…";
        Request(register ? "register" : "login", new ArcadeApi.Credentials { username = name, password = password },
            (reply, _, error) =>
            {
                busy = false;
                primary.interactable = secondary.interactable = true;
                if (reply == null || reply.userId <= 0 || string.IsNullOrEmpty(reply.token))
                {
                    message.text = error ?? "Invalid account response. Try again.";
                    return;
                }
                token = reply.token;
                username = reply.username;
                accountId = reply.userId;
                passwordInput.text = "";
                Menu();
            }, authenticated: false);
    }

    private void Menu(string notice = null)
    {
        Show(Screen.Menu);
        var panel = Panel("Air Bullets", "Signed in as " + username);
        primary = Action(panel, "Solo", 0, 153, 424, () => Launch(Mode.Solo), true);
        Action(panel, "Multiplayer", 0, 211, 424, () => Multiplayer());
        Action(panel, "Leaderboard", 0, 269, 424, Leaderboard);
        Action(panel, "Logout", 0, 327, 424, Logout);
        message = Text(Box(panel, "Feedback", 0, 393, 424, 65), notice ?? "", 17, Red);
        Select(primary.gameObject);
    }

    private void Multiplayer(string notice = null)
    {
        Show(Screen.Multiplayer);
        var panel = Panel("Multiplayer", "Two pilots. One wave.");
        primary = Action(panel, "Host Match", 0, 153, 424, () => Launch(Mode.Host), true);
        Action(panel, "Join Match", 0, 211, 424, () => Launch(Mode.Join));
        Action(panel, "Back", 0, 269, 424, () => Menu());
        message = Text(Box(panel, "Feedback", 0, 342, 424, 85), notice ?? "", 17, Red);
        Select(primary.gameObject);
    }

    private void Logout()
    {
        string priorToken = token;
        ClearAccount();
        StartCoroutine(ArcadeApi.Send(BaseUrl, "logout", priorToken, "{}", (_, _, _) => { }));
        Login();
    }

    private static void ClearAccount()
    {
        token = username = null;
        accountId = 0;
    }

    private void Request(string path, object body, Action<ArcadeApi.Reply, long, string> done, bool authenticated = true)
    {
        int version = generation;
        StartCoroutine(ArcadeApi.Send(BaseUrl, path, authenticated ? token : null, body, (reply, code, error) =>
        {
            if (version != generation || resetting) return;
            if (authenticated && code == 401)
            {
                ClearAccount();
                if (network != null && network.IsListening) EndSession("Session expired. Log in again.");
                else Login("Session expired. Log in again.");
                return;
            }
            done(reply, code, error);
        }));
    }

    private void Launch(Mode next)
    {
        if (network == null)
        {
            foreach (var candidate in FindObjectsByType<NetworkManager>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (candidate.gameObject.scene != gameObject.scene &&
                    candidate != NetworkManager.Singleton) continue;
                network = candidate;
                break;
            }
        }
        if (game == null) game = GameManager.Instance;
        if (network == null || game == null)
        {
            const string missing = "MainScene is missing its NetworkManager or GameManager. Reopen MainScene and try again.";
            if (next == Mode.Solo) Menu(missing);
            else Multiplayer(missing);
            return;
        }
        mode = next;
        Show(Screen.Connecting);
        var panel = Panel(next == Mode.Solo ? "Solo" : "Multiplayer", "Preparing local session", 365);
        message = Text(Box(panel, "Feedback", 0, 153, 424, 55), "Checking backend…", 22, Ink);
        Action(panel, "Cancel", 0, 231, 424, () =>
        {
            if (network.IsListening) EndSession("Connection cancelled.");
            else if (mode == Mode.Solo) Menu();
            else Multiplayer();
        });
        connectionDeadline = Time.realtimeSinceStartupAsDouble + 15;
        var path = next == Mode.Host ? "matches" : next == Mode.Join ? "matches/ticket" : "session";
        Request(path, next == Mode.Solo ? null : next == Mode.Host ? "{\"mode\":\"coop\"}" : "{}", (reply, _, error) =>
        {
            if (reply == null)
            {
                if (next == Mode.Solo) Menu(error);
                else Multiplayer(error);
                return;
            }
            if (next == Mode.Host && string.IsNullOrEmpty(reply.matchId) ||
                next == Mode.Join && string.IsNullOrEmpty(reply.ticket))
            {
                Multiplayer("Backend did not return connection details. Try again.");
                return;
            }
            matchId = reply.matchId;
            game.Configure(next == Mode.Solo);
            network.gameObject.SetActive(true);
            network.NetworkConfig.ConnectionApproval = true;
            network.NetworkConfig.ConnectionData = next == Mode.Join ? Encoding.UTF8.GetBytes(reply.ticket) : Array.Empty<byte>();
            network.ConnectionApprovalCallback = next == Mode.Join ? null : Approve;
            network.OnClientConnectedCallback += Connected;
            network.OnClientDisconnectCallback += Disconnected;
            message.text = "Connecting…";
            bool started = next == Mode.Join ? network.StartClient() : network.StartHost();
            if (!started) EndSession("Could not start local session. Check whether port 7777 is in use.");
            else if (next != Mode.Join && page == Screen.Connecting) Match();
        });
    }

    private void Approve(NetworkManager.ConnectionApprovalRequest request, NetworkManager.ConnectionApprovalResponse response)
    {
        if (request.ClientNetworkId == NetworkManager.ServerClientId)
        {
            response.CreatePlayerObject = response.Approved = true;
            return;
        }
        if (mode == Mode.Solo)
        {
            response.Reason = "This session is Solo.";
            return;
        }
        if (approvalPending || guestAccount != 0 || resetting || request.Payload == null || request.Payload.Length != 48)
        {
            response.Reason = "Match full or unavailable.";
            return;
        }
        approvalPending = response.Pending = true;
        var ticket = new ArcadeApi.Ticket { ticket = Encoding.UTF8.GetString(request.Payload) };
        StartCoroutine(ArcadeApi.Send(BaseUrl, "matches/" + matchId + "/join", token, ticket, (reply, _, error) =>
        {
            approvalPending = false;
            response.Approved = !resetting && reply?.userId > 0;
            response.CreatePlayerObject = response.Approved;
            if (response.Approved)
            {
                guestAccount = reply.userId;
                response.Position = new Vector3(1.2f, -2.7f, 0);
                connectionDeadline = Time.realtimeSinceStartupAsDouble + 12;
            }
            else response.Reason = error ?? "Match unavailable.";
            response.Pending = false;
        }));
    }

    private void Connected(ulong clientId)
    {
        if (page == Screen.Connecting && clientId == network.LocalClientId) Match();
    }

    private void Disconnected(ulong clientId)
    {
        if (resetting || clientId != network.LocalClientId) return;
        var reason = network.DisconnectReason;
        EndSession(string.IsNullOrEmpty(reason) ? "Disconnected. Host or join again." : reason);
    }

    private void EndSession(string notice = null)
    {
        if (resetting) return;
        resetting = true;
        nextMenuMessage = notice;
        StartCoroutine(ReturnAfterShutdown());
    }

    private IEnumerator ReturnAfterShutdown()
    {
        yield return null;
        if (network != null)
        {
            if (network.IsListening) network.Shutdown();
            // NGO can begin shutdown during a disconnect callback. Let it finish before remaking the scene.
            yield return null;
            while (network != null && (network.IsListening || network.ShutdownInProgress)) yield return null;
            if (network != null) Destroy(network.gameObject);
        }
        yield return null;
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    private void Match()
    {
        Show(Screen.Match);
        var band = Box(screen, "HUD", 0, 13, 806, 64);
        PaperSurface(band, PanelColor);
        stats = Text(Box(band, "Pilot and HP", -185, 4, 400, 54), username, 20, White, bold: true);
        wave = Text(Box(band, "Wave and score", 194, 4, 363, 54), "", 19, White,
            TextAlignmentOptions.MidlineRight, true);
        var center = Rect(screen, "Countdown", new Vector2(.5f, .5f), new Vector2(.5f, .5f));
        center.sizeDelta = new Vector2(560, 118);
        countdown = Text(center, "", 49, Cyan, TextAlignmentOptions.Center, true);
        UseDisplayFont(countdown);
        var bottom = Rect(screen, "Controls", new Vector2(.5f, 0), new Vector2(.5f, 0));
        bottom.anchoredPosition = new Vector2(0, 72);
        Action(bottom, "Leave Match", 0, 0, 146, () => EndSession("Match closed."));
        var plate = Box(bottom, "Weapon", -225, 0, 232, 48);
        PaperSurface(plate, PanelColor);
        weapon = Text(Fill(plate, "Weapon status"), "", 17, White, TextAlignmentOptions.Center, true);
        Select(null);
    }

    private void ResultScreen()
    {
        Show(Screen.Result);
        bool solo = game.Solo.Value;
        var scores = ScoreManager.Instance;
        int hostScore = scores.HostScore.Value;
        int clientScore = scores.ClientScore.Value;
        int score = solo ? game.FinalScore.Value : network.IsHost ? hostScore : clientScore;
        bool draw = !solo && hostScore == clientScore;
        bool won = solo ? game.Won.Value : score > (network.IsHost ? clientScore : hostScore);
        string subtitle = solo ? "Solo sortie complete" : game.Won.Value ? "Wave cleared" : "Team down";
        var panel = Panel(draw ? "DRAW" : won ? "YOU WIN" : "YOU LOSE", subtitle);
        panel.Find("Title").GetComponent<TextMeshProUGUI>().color = draw ? Ink : won ? Moss : Red;
        string scoreLabel = solo ? "Match Score  " + score : $"Host {hostScore}    /    Client {clientScore}";
        Text(Box(panel, "Match score", 0, 140, 424, 57), scoreLabel, 34, Ink, bold: true);
        highScore = Text(Box(panel, "Personal high score", 0, 200, 424, 44), "", 25, Moss);
        message = Text(Box(panel, "Save status", 0, 253, 424, 61), "", 17, Muted, TextAlignmentOptions.TopLeft);
        primary = Action(panel, "Back to Menu", 0, 385, 424, () => EndSession(), true);
        retry = Action(panel, "Retry Save", 0, 327, 424, SaveMatch);
        retry.gameObject.SetActive(false);
        Select(primary.gameObject);

        if (game.Solo.Value)
        {
            string key = "PlaneArcade.SoloBest." + accountId;
            int best = Mathf.Max(score, soloBests.TryGetValue(accountId, out int remembered) ? remembered : 0);
            try
            {
                best = Mathf.Max(best, PlayerPrefs.GetInt(key));
                PlayerPrefs.SetInt(key, best);
                PlayerPrefs.Save();
                message.text = "Saved locally.";
            }
            catch (PlayerPrefsException)
            {
                message.text = "Local storage unavailable. Best score kept for this session.";
            }
            soloBests[accountId] = best;
            highScore.text = "Solo Best  " + best;
            return;
        }

        highScore.text = "Personal High Score  …";
        shownSaveState = (GameManager.SaveStatus)(-1);
        if (network.IsHost) SaveMatch();
    }

    private void SaveMatch()
    {
        if (saveBusy || !network.IsHost || game.Saved.Value == GameManager.SaveStatus.Saved) return;
        saveBusy = true;
        game.Saved.Value = GameManager.SaveStatus.Saving;
        var result = new ArcadeApi.Result
        {
            hostScore = ScoreManager.Instance.HostScore.Value,
            guestScore = ScoreManager.Instance.ClientScore.Value,
            won = game.Won.Value,
        };
        Request("matches/" + matchId + "/coop-result", result, (reply, _, error) =>
        {
            saveBusy = false;
            game.Saved.Value = reply == null ? GameManager.SaveStatus.Failed : GameManager.SaveStatus.Saved;
            if (reply == null)
            {
                UpdateResult();
                message.text = error;
            }
        });
    }

    private void UpdateResult()
    {
        if (game.Solo.Value || shownSaveState == game.Saved.Value) return;
        shownSaveState = game.Saved.Value;
        retry.gameObject.SetActive(network.IsHost && shownSaveState == GameManager.SaveStatus.Failed);
        primary.interactable = shownSaveState != GameManager.SaveStatus.Saving;
        message.text = shownSaveState switch
        {
            GameManager.SaveStatus.Saving => "Saving player scores…",
            GameManager.SaveStatus.Saved => "Match saved.",
            GameManager.SaveStatus.Failed => network.IsHost ? "Save failed. Retry this result." : "Save failed. The host can retry.",
            _ => "Waiting for host to save the result…"
        };
        if (shownSaveState == GameManager.SaveStatus.Saved) FetchHighScore();
    }

    private void FetchHighScore()
    {
        if (highScoreLoaded) return;
        highScoreLoaded = true;
        Request("coop/highscore", null, (reply, _, error) =>
        {
            if (reply != null)
            {
                highScore.text = "Personal High Score  " + reply.highScore;
                retry.gameObject.SetActive(false);
            }
            else
            {
                highScoreLoaded = false;
                highScore.text = "Personal High Score unavailable";
                message.text = error;
                retry.onClick.RemoveAllListeners();
                retry.GetComponentInChildren<TextMeshProUGUI>().text = "Retry High Score";
                retry.onClick.AddListener(() => { retry.gameObject.SetActive(false); FetchHighScore(); });
                retry.gameObject.SetActive(true);
            }
        });
    }

    private void Leaderboard()
    {
        Show(Screen.Leaderboard);
        var panel = Panel("Leaderboard", "Co-op best scores", 531, 650);
        var header = Box(panel, "Column headings", 0, 137, 540, 29);
        Row(header, "RANK", "USERNAME", "BEST SCORE", Moss);
        var body = Box(panel, "Top 10", 0, 173, 540, 253);
        Surface(body, PaperShadow, true);
        var scroll = body.gameObject.AddComponent<ScrollRect>();
        var view = Fill(body, "Viewport");
        view.gameObject.AddComponent<RectMask2D>();
        boardRows = Rect(view, "Players", new Vector2(0, 1), Vector2.one);
        boardRows.pivot = new Vector2(.5f, 1);
        scroll.viewport = view;
        scroll.content = boardRows;
        scroll.horizontal = false;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        message = Text(Box(panel, "Feedback", 0, 433, 540, 23), "", 17, Red);
        refresh = Action(panel, "Refresh", 136, 461, 264, FetchLeaderboard, true);
        Action(panel, "Back", -136, 461, 264, () => Menu());
        Select(refresh.gameObject);
        FetchLeaderboard();
    }

    private void FetchLeaderboard()
    {
        if (busy) return;
        busy = true;
        refresh.interactable = false;
        message.text = "Loading leaderboard…";
        Request("coop/leaderboard", null, (reply, _, error) =>
        {
            busy = false;
            refresh.interactable = true;
            foreach (Transform row in boardRows)
            {
                row.gameObject.SetActive(false);
                Destroy(row.gameObject);
            }
            int count = reply?.data?.Length ?? 0;
            boardRows.sizeDelta = new Vector2(0, count * 37);
            boardRows.anchoredPosition = Vector2.zero;
            message.text = reply == null ? error : count == 0 ? "No saved co-op matches yet." : "";
            for (int i = 0; i < count; i++)
            {
                var entry = reply.data[i];
                var row = Box(boardRows, "Rank " + (i + 1), 0, i * 37, 540, 36);
                if (i % 2 == 0) Surface(row, Paper);
                Row(row, "#" + (i + 1), entry.username, entry.score.ToString(), Ink);
            }
        }, authenticated: false);
    }

    private static void Row(RectTransform parent, string rank, string playerName, string score, Color color)
    {
        Text(Box(parent, "Rank", -212, 0, 85, parent.sizeDelta.y), rank, 17, color);
        Text(Box(parent, "Username", -10, 0, 282, parent.sizeDelta.y), playerName, 17, color);
        Text(Box(parent, "Best score", 183, 0, 135, parent.sizeDelta.y), score, 17, color,
            TextAlignmentOptions.MidlineRight, true);
    }
}
