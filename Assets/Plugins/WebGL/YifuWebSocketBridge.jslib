mergeInto(LibraryManager.library, {
  YifuDetectWebHostPlatform__deps: ['$lengthBytesUTF8', '$stringToUTF8'],
  YifuDetectWebHostPlatform: function () {
    var host = "webgl";
    try {
      if (typeof wx !== "undefined" && wx.connectSocket) host = "wechat_minigame";
      else if (typeof tt !== "undefined" && tt.connectSocket) host = "douyin_minigame";
      else if (typeof ks !== "undefined" && ks.connectSocket) host = "kuaishou_minigame";
      else if (typeof qq !== "undefined" && qq.connectSocket) host = "qq_minigame";
      else if (typeof bl !== "undefined" && bl.connectSocket) host = "bilibili_minigame";
      else if (typeof my !== "undefined" && my.connectSocket) host = "alipay_minigame";
      else if (typeof qg !== "undefined" && qg.connectSocket) host = "quickgame_huawei";
      else if (typeof window !== "undefined") {
        if (window.DiscordSDK || window.__DISCORD_ACTIVITY__) host = "discord";
        else if (window.ytgame) host = "youtube_playables";
        else if (window.PokiSDK) host = "poki";
        else if (window.CrazyGames) host = "crazygames";
        else if (window.Telegram && window.Telegram.WebApp) host = "telegram";
      }
    } catch (e) {}
    var len = lengthBytesUTF8(host) + 1;
    var buf = _malloc(len);
    stringToUTF8(host, buf, len);
    return buf;
  },

  YifuWsConnect__deps: ['$UTF8ToString', '$SendMessage'],
  YifuWsConnect: function (urlPtr, gameObjectPtr) {
    var url = UTF8ToString(urlPtr);
    var goName = UTF8ToString(gameObjectPtr);
    if (!window.__yifuWsState) {
      window.__yifuWsState = { nextId: 1, sockets: {} };
    }
    var id = window.__yifuWsState.nextId++;

    function isActive() {
      return !!(window.__yifuWsState && window.__yifuWsState.sockets[id]);
    }

    function notify(method, payload) {
      try {
        if (typeof SendMessage === "function") {
          SendMessage(goName, method, payload || "");
        }
      } catch (e) {}
    }

    var mini = null;
    if (typeof wx !== "undefined" && wx.connectSocket) mini = wx;
    else if (typeof tt !== "undefined" && tt.connectSocket) mini = tt;
    else if (typeof ks !== "undefined" && ks.connectSocket) mini = ks;
    else if (typeof qq !== "undefined" && qq.connectSocket) mini = qq;
    else if (typeof bl !== "undefined" && bl.connectSocket) mini = bl;
    else if (typeof my !== "undefined" && my.connectSocket) mini = my;
    else if (typeof qg !== "undefined" && qg.connectSocket) mini = qg;

    if (mini) {
      var task = mini.connectSocket({ url: url });
      window.__yifuWsState.sockets[id] = { kind: "mini", handle: task };
      task.onOpen(function () { if (isActive()) notify("OnJsWsOpen", String(id)); });
      task.onMessage(function (res) {
        if (!isActive()) return;
        var text = typeof res.data === "string" ? res.data : "";
        notify("OnJsWsMessage", text);
      });
      task.onError(function (err) {
        if (isActive()) notify("OnJsWsError", (err && err.errMsg) ? err.errMsg : "minigame_ws_error");
      });
      task.onClose(function () {
        if (!isActive()) return;
        delete window.__yifuWsState.sockets[id];
        notify("OnJsWsClose", String(id));
      });
      return id;
    }

    var ws = new WebSocket(url);
    window.__yifuWsState.sockets[id] = { kind: "browser", handle: ws };
    ws.onopen = function () { if (isActive()) notify("OnJsWsOpen", String(id)); };
    ws.onmessage = function (ev) {
      if (isActive() && typeof ev.data === "string") notify("OnJsWsMessage", ev.data);
    };
    ws.onerror = function () { if (isActive()) notify("OnJsWsError", "browser_ws_error"); };
    ws.onclose = function () {
      if (!isActive()) return;
      delete window.__yifuWsState.sockets[id];
      notify("OnJsWsClose", String(id));
    };
    return id;
  },

  YifuWsSend__deps: ['$UTF8ToString'],
  YifuWsSend: function (id, msgPtr) {
    if (!window.__yifuWsState || !window.__yifuWsState.sockets[id]) return 0;
    var entry = window.__yifuWsState.sockets[id];
    var msg = UTF8ToString(msgPtr);
    try {
      if (entry.kind === "mini") {
        entry.handle.send({ data: msg });
        return 1;
      }
      if (entry.handle.readyState === 1) {
        entry.handle.send(msg);
        return 1;
      }
    } catch (e) {}
    return 0;
  },

  YifuWsClose: function (id) {
    if (!window.__yifuWsState || !window.__yifuWsState.sockets[id]) return;
    var entry = window.__yifuWsState.sockets[id];
    delete window.__yifuWsState.sockets[id];
    try {
      if (entry.kind === "mini") entry.handle.close({});
      else entry.handle.close();
    } catch (e) {}
  },

  YifuMiniGameShareInvite__deps: ['$UTF8ToString'],
  YifuMiniGameShareInvite: function (roomCodePtr, titlePtr) {
    var code = UTF8ToString(roomCodePtr);
    var title = UTF8ToString(titlePtr);
    try {
      var mini = (typeof wx !== "undefined" && wx.shareAppMessage) ? wx
        : ((typeof tt !== "undefined" && tt.shareAppMessage) ? tt
        : ((typeof ks !== "undefined" && ks.shareAppMessage) ? ks
        : ((typeof qq !== "undefined" && qq.shareAppMessage) ? qq : null)));
      if (mini) {
        mini.shareAppMessage({ title: title, query: "room=" + encodeURIComponent(code) });
        return 1;
      }
      if (typeof navigator !== "undefined" && navigator.clipboard && navigator.clipboard.writeText) {
        navigator.clipboard.writeText(code);
        return 2;
      }
    } catch (e) {}
    return 0;
  },

  YifuMiniGameShowRewardedAd__deps: ['$UTF8ToString', '$SendMessage'],
  YifuMiniGameShowRewardedAd: function (adUnitIdPtr, gameObjectPtr) {
    var adUnitId = UTF8ToString(adUnitIdPtr);
    var goName = UTF8ToString(gameObjectPtr);
    try {
      var mini = (typeof wx !== "undefined" && wx.createRewardedVideoAd) ? wx
        : ((typeof tt !== "undefined" && tt.createRewardedVideoAd) ? tt
        : ((typeof ks !== "undefined" && ks.createRewardedVideoAd) ? ks : null));
      if (!mini || !adUnitId) return 0;
      var ad = mini.createRewardedVideoAd({ adUnitId: adUnitId });
      ad.onClose(function (res) {
        var ended = (!res || res.isEnded) ? "1" : "0";
        if (typeof SendMessage === "function") SendMessage(goName, "OnJsRewardedAdResult", ended);
      });
      ad.show().catch(function () {
        ad.load().then(function () { return ad.show(); }).catch(function () {
          if (typeof SendMessage === "function") SendMessage(goName, "OnJsRewardedAdResult", "0");
        });
      });
      return 1;
    } catch (e) {}
    return 0;
  },

  YifuMiniGameRequestPay__deps: ['$UTF8ToString', '$SendMessage'],
  YifuMiniGameRequestPay: function (itemIdPtr, priceCents, gameObjectPtr) {
    var itemId = UTF8ToString(itemIdPtr);
    var goName = UTF8ToString(gameObjectPtr);
    try {
      if (typeof wx !== "undefined" && wx.requestMidasPayment) {
        wx.requestMidasPayment({
          mode: "game",
          env: 0,
          offerId: window.__YIFU_WX_OFFER_ID || "",
          currencyType: "CNY",
          buyQuantity: Math.max(1, Math.round(priceCents / 10)),
          success: function () {
            if (typeof SendMessage === "function") SendMessage(goName, "OnJsMiniGamePayResult", "ok:" + itemId);
          },
          fail: function () {
            if (typeof SendMessage === "function") SendMessage(goName, "OnJsMiniGamePayResult", "fail:" + itemId);
          }
        });
        return 1;
      }
      if (typeof tt !== "undefined" && tt.pay) {
        return 0;
      }
    } catch (e) {}
    return 0;
  },

  YifuGetMiniGameTopInsetRatio: function () {
    try {
      var mini = (typeof wx !== "undefined" && wx.getMenuButtonBoundingClientRect) ? wx
        : ((typeof tt !== "undefined" && tt.getMenuButtonBoundingClientRect) ? tt
        : ((typeof ks !== "undefined" && ks.getMenuButtonBoundingClientRect) ? ks : null));
      if (!mini || typeof mini.getSystemInfoSync !== "function") return 0.0;
      var sys = mini.getSystemInfoSync();
      var rect = mini.getMenuButtonBoundingClientRect();
      if (!sys || !rect || !sys.windowHeight || sys.windowHeight <= 0) return 0.0;
      return Math.max(0.0, Math.min(0.14, (rect.bottom + 6) / sys.windowHeight));
    } catch (e) {}
    return 0.0;
  }
});
