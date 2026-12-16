mergeInto(LibraryManager.library, {
    WS_CreateAndConnect: function(urlPtr) {
        var url = UTF8ToString(urlPtr);
        if (!Module._csWsState) {
            Module._csWsState = { nextId: 1, sockets: {} };
        }
        var id = Module._csWsState.nextId++;
        var entry = {
            ws: null,
            state: 0, // 0=Connecting, 1=Open, 2=Closed, 3=Error
            queue: [],
            error: ""
        };
        Module._csWsState.sockets[id] = entry;

        try {
            var ws = new WebSocket(url);
            entry.ws = ws;
            ws.onopen = function() {
                entry.state = 1;
            };
            ws.onmessage = function(ev) {
                if (typeof ev.data === "string") {
                    entry.queue.push(ev.data);
                }
            };
            ws.onerror = function() {
                entry.error = "WebSocket connection failed: " + url;
                if (entry.state === 0) entry.state = 3;
            };
            ws.onclose = function() {
                if (entry.state !== 3) entry.state = 2;
            };
        } catch (e) {
            entry.state = 3;
            entry.error = String(e || "WebSocket exception");
        }
        return id;
    },

    WS_GetState: function(id) {
        if (!Module._csWsState || !Module._csWsState.sockets[id]) return 2;
        return Module._csWsState.sockets[id].state;
    },

    WS_Send: function(id, msgPtr) {
        if (!Module._csWsState || !Module._csWsState.sockets[id]) return 0;
        var entry = Module._csWsState.sockets[id];
        if (!entry.ws || entry.ws.readyState !== 1) return 0;
        try {
            entry.ws.send(UTF8ToString(msgPtr));
            return 1;
        } catch (e) {
            return 0;
        }
    },

    WS_PollMessage: function(id) {
        if (!Module._csWsState || !Module._csWsState.sockets[id]) return 0;
        var entry = Module._csWsState.sockets[id];
        if (entry.queue.length === 0) return 0;
        var msg = entry.queue.shift();
        var len = lengthBytesUTF8(msg) + 1;
        var buf = _malloc(len);
        stringToUTF8(msg, buf, len);
        return buf;
    },

    WS_GetLastError: function(id) {
        if (!Module._csWsState || !Module._csWsState.sockets[id]) return 0;
        var err = Module._csWsState.sockets[id].error || "";
        if (!err) return 0;
        var len = lengthBytesUTF8(err) + 1;
        var buf = _malloc(len);
        stringToUTF8(err, buf, len);
        return buf;
    },

    WS_Close: function(id) {
        if (!Module._csWsState || !Module._csWsState.sockets[id]) return;
        var entry = Module._csWsState.sockets[id];
        try {
            if (entry.ws && (entry.ws.readyState === 0 || entry.ws.readyState === 1)) {
                entry.ws.close();
            }
        } catch (_) {}
        entry.state = 2;
        delete Module._csWsState.sockets[id];
    },

    WS_GetPageHostname: function() {
        var host = (typeof window !== "undefined" && window.location && window.location.hostname)
            ? window.location.hostname
            : "";
        var len = lengthBytesUTF8(host) + 1;
        var buf = _malloc(len);
        stringToUTF8(host, buf, len);
        return buf;
    }
});
