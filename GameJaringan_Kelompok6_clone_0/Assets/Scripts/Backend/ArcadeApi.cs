using System;
using System.Collections;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

public static class ArcadeApi
{
    [Serializable] public class Credentials { public string username; public string password; }
    [Serializable] public class Ticket { public string ticket; }
    [Serializable] public class Result { public int hostScore; public int guestScore; public bool won; }
    [Serializable] public class Reply
    {
        public string status;
        public string message;
        public string username;
        public string token;
        public string ticket;
        public string matchId;
        public int userId;
        public int highScore;
        public LeaderboardEntry[] data;
    }

    public static IEnumerator Send(string baseUrl, string path, string token, object body,
        Action<Reply, long, string> done)
    {
        using var request = new UnityWebRequest(baseUrl.TrimEnd('/') + "/api/" + path,
            body == null ? UnityWebRequest.kHttpVerbGET : UnityWebRequest.kHttpVerbPOST);
        request.timeout = 6;
        request.downloadHandler = new DownloadHandlerBuffer();
        if (body != null)
        {
            string json = body is string raw ? raw : JsonUtility.ToJson(body);
            request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
            request.SetRequestHeader("Content-Type", "application/json");
        }
        if (!string.IsNullOrEmpty(token)) request.SetRequestHeader("Authorization", "Bearer " + token);
        yield return request.SendWebRequest();

        Reply reply = null;
        if (!string.IsNullOrWhiteSpace(request.downloadHandler.text))
        {
            try { reply = JsonUtility.FromJson<Reply>(request.downloadHandler.text); }
            catch (ArgumentException) { }
        }
        bool ok = request.result == UnityWebRequest.Result.Success && reply?.status == "success";
        string error = ok ? null : reply?.message ?? (request.responseCode == 0
            ? "Backend unavailable or timed out. Check the server and try again."
            : "Unexpected backend response. Try again.");
        done(ok ? reply : null, request.responseCode, error);
    }
}
