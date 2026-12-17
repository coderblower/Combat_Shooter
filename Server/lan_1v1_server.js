#!/usr/bin/env node
/**
 * Combat Strike - Zero-Dependency LAN 1v1 WebSocket Relay & WebGL HTTP Server
 * - WebSocket server on 0.0.0.0:7777 (TCP_NODELAY) for 1v1 real-player sync
 * - HTTP fallback server on 0.0.0.0:8080 serving Builds/WebGL at /game/
 */

'use strict';

const http = require('http');
const crypto = require('crypto');
const fs = require('fs');
const path = require('path');
const os = require('os');

const WS_PORT = parseInt(process.env.WS_PORT || '7777', 10);
const HTTP_PORT = parseInt(process.env.HTTP_PORT || '8080', 10);
const ROOT_DIR = path.resolve(__dirname, '..');
const WEBGL_DIR = path.join(ROOT_DIR, 'Builds', 'WebGL');

const WS_GUID = '258EAFA5-E914-47DA-95CA-C5AB0DC85B11';

const MIME_TYPES = {
  '.html': 'text/html; charset=utf-8',
  '.js': 'application/javascript; charset=utf-8',
  '.wasm': 'application/wasm',
  '.data': 'application/octet-stream',
  '.css': 'text/css; charset=utf-8',
  '.png': 'image/png',
  '.jpg': 'image/jpeg',
  '.jpeg': 'image/jpeg',
  '.svg': 'image/svg+xml',
  '.ico': 'image/x-icon',
  '.json': 'application/json; charset=utf-8',
  '.txt': 'text/plain; charset=utf-8',
  '.unityweb': 'application/octet-stream'
};

function getLanIps() {
  const ips = [];
  const ifaces = os.networkInterfaces();
  for (const name of Object.keys(ifaces)) {
    for (const iface of ifaces[name] || []) {
      if (iface.family === 'IPv4' && !iface.internal) {
        ips.push(iface.address);
      }
    }
  }
  return ips;
}

// --- Minimal RFC 6455 WebSocket Frame Codec ---
function encodeWsFrame(opcode, payloadBuf) {
  const len = payloadBuf.length;
  let header;
  if (len < 126) {
    header = Buffer.alloc(2);
    header[0] = 0x80 | opcode;
    header[1] = len;
  } else if (len < 65536) {
    header = Buffer.alloc(4);
    header[0] = 0x80 | opcode;
    header[1] = 126;
    header.writeUInt16BE(len, 2);
  } else {
    header = Buffer.alloc(10);
    header[0] = 0x80 | opcode;
    header[1] = 127;
    header.writeUInt32BE(0, 2);
    header.writeUInt32BE(len, 6);
  }
  return Buffer.concat([header, payloadBuf]);
}

class WsPeer {
  constructor(socket, remoteAddr) {
    this.socket = socket;
    this.remoteAddr = remoteAddr;
    this.closed = false;
    this.buffer = Buffer.alloc(0);
    this.fragChunks = [];
    this.fragOpcode = 0;
    this.slot = null; // 'host' | 'client'
    this.playerName = 'Player';
    this.onMessage = null;
    this.onClose = null;

    socket.setNoDelay(true);
    socket.on('data', (chunk) => this._onData(chunk));
    socket.on('close', () => this._handleClose());
    socket.on('error', () => this._handleClose());
  }

  sendJson(obj) {
    this.sendText(JSON.stringify(obj));
  }

  sendText(text) {
    if (this.closed || this.socket.destroyed) return;
    try {
      const buf = Buffer.from(text, 'utf8');
      this.socket.write(encodeWsFrame(0x1, buf));
    } catch (_) {
      this._handleClose();
    }
  }

  close(code = 1000) {
    if (this.closed) return;
    try {
      const buf = Buffer.alloc(2);
      buf.writeUInt16BE(code, 0);
      this.socket.write(encodeWsFrame(0x8, buf));
    } catch (_) {}
    this.socket.end();
    this._handleClose();
  }

  _handleClose() {
    if (this.closed) return;
    this.closed = true;
    if (this.onClose) this.onClose(this);
  }

  _onData(chunk) {
    this.buffer = Buffer.concat([this.buffer, chunk]);
    while (this.buffer.length >= 2) {
      const b0 = this.buffer[0];
      const b1 = this.buffer[1];
      const fin = (b0 & 0x80) !== 0;
      const opcode = b0 & 0x0f;
      const masked = (b1 & 0x80) !== 0;
      let payloadLen = b1 & 0x7f;
      let offset = 2;

      if (payloadLen === 126) {
        if (this.buffer.length < 4) return;
        payloadLen = this.buffer.readUInt16BE(2);
        offset = 4;
      } else if (payloadLen === 127) {
        if (this.buffer.length < 10) return;
        const hi = this.buffer.readUInt32BE(2);
        const lo = this.buffer.readUInt32BE(6);
        payloadLen = hi * 4294967296 + lo;
        offset = 10;
      }

      if (payloadLen > 1024 * 1024) {
        this.close(1009);
        return;
      }

      const maskLen = masked ? 4 : 0;
      if (this.buffer.length < offset + maskLen + payloadLen) return;

      let maskKey = null;
      if (masked) {
        maskKey = this.buffer.subarray(offset, offset + 4);
        offset += 4;
      }

      const payload = Buffer.from(this.buffer.subarray(offset, offset + payloadLen));
      this.buffer = this.buffer.subarray(offset + payloadLen);

      if (masked && maskKey) {
        for (let i = 0; i < payload.length; i++) {
          payload[i] ^= maskKey[i & 3];
        }
      }

      if (opcode === 0x8) {
        this.close(1000);
        return;
      }
      if (opcode === 0x9) {
        // Ping -> Pong
        if (!this.closed && !this.socket.destroyed) {
          this.socket.write(encodeWsFrame(0xA, payload));
        }
        continue;
      }
      if (opcode === 0xA) {
        continue;
      }

      if (opcode === 0x1 || opcode === 0x2) {
        if (fin) {
          if (opcode === 0x1 && this.onMessage) {
            this.onMessage(this, payload.toString('utf8'));
          }
        } else {
          this.fragOpcode = opcode;
          this.fragChunks = [payload];
        }
      } else if (opcode === 0x0) {
        this.fragChunks.push(payload);
        if (fin) {
          const full = Buffer.concat(this.fragChunks);
          const origOp = this.fragOpcode;
          this.fragChunks = [];
          this.fragOpcode = 0;
          if (origOp === 0x1 && this.onMessage) {
            this.onMessage(this, full.toString('utf8'));
          }
        }
      }
    }
  }
}

// --- 1v1 Room State ---
const room = {
  host: null,
  client: null,
  hostName: 'Host',
  clientName: 'Challenger',
  matchMinutes: 4,
  scoreToWin: 3,
  started: false
};

function log(msg) {
  const ts = new Date().toISOString().substring(11, 19);
  console.log(`[${ts}] ${msg}`);
}

function handlePeerMessage(peer, rawText) {
  let msg;
  try {
    msg = JSON.parse(rawText);
  } catch (_) {
    return;
  }
  if (!msg || typeof msg.type !== 'string') return;

  switch (msg.type) {
    case 'ping':
      peer.sendJson({ type: 'pong', t: msg.t || 0 });
      return;

    case 'query_room':
      peer.sendJson({
        type: 'room_info',
        hasHost: room.host !== null,
        hostName: room.hostName,
        matchMinutes: room.matchMinutes,
        scoreToWin: room.scoreToWin,
        playerCount: (room.host ? 1 : 0) + (room.client ? 1 : 0)
      });
      return;

    case 'host_create':
      if (room.host && room.host !== peer && !room.host.closed) {
        peer.sendJson({ type: 'error', message: 'A 1v1 host lobby is already active on this server.' });
        return;
      }
      room.host = peer;
      room.client = null;
      room.started = false;
      room.hostName = String(msg.name || 'HOST PLAYER').slice(0, 24);
      room.matchMinutes = Math.max(2, Math.min(10, parseInt(msg.matchMinutes || 4, 10) || 4));
      room.scoreToWin = Math.max(1, Math.min(10, parseInt(msg.scoreToWin || 3, 10) || 3));
      peer.slot = 'host';
      peer.playerName = room.hostName;
      log(`Host created 1v1 lobby: "${room.hostName}" (${room.matchMinutes}m, ${room.scoreToWin} caps) from ${peer.remoteAddr}`);
      peer.sendJson({
        type: 'hosted',
        slot: 'host',
        team: 0,
        lanIps: getLanIps(),
        matchMinutes: room.matchMinutes,
        scoreToWin: room.scoreToWin
      });
      return;

    case 'join_room':
      if (!room.host || room.host.closed) {
        peer.sendJson({
          type: 'error',
          message: 'No active 1v1 host found. Ask the host to open CREATE LOBBY -> HOST 1v1 LAN.'
        });
        return;
      }
      if (room.client && room.client !== peer && !room.client.closed) {
        peer.sendJson({ type: 'error', message: '1v1 lobby is already full (2/2 players).' });
        return;
      }
      room.client = peer;
      room.clientName = String(msg.name || 'CHALLENGER').slice(0, 24);
      peer.slot = 'client';
      peer.playerName = room.clientName;
      log(`Client joined 1v1 lobby: "${room.clientName}" from ${peer.remoteAddr}`);

      peer.sendJson({
        type: 'joined',
        slot: 'client',
        team: 1,
        hostName: room.hostName,
        matchMinutes: room.matchMinutes,
        scoreToWin: room.scoreToWin
      });

      room.host.sendJson({
        type: 'peer_joined',
        peerName: room.clientName,
        peerTeam: 1
      });

      // Automatically start synchronized 1v1 match for both peers
      room.started = true;
      const startPayload = {
        type: 'start_match',
        matchMinutes: room.matchMinutes,
        scoreToWin: room.scoreToWin,
        hostName: room.hostName,
        clientName: room.clientName
      };
      room.host.sendJson(startPayload);
      room.client.sendJson(startPayload);
      log(`1v1 Match started: ${room.hostName} (Blue) vs ${room.clientName} (Red)`);
      return;

    case 'leave':
      handlePeerDisconnect(peer);
      return;

    default:
      // Relay gameplay packets directly to the opposing peer
      if (peer === room.host && room.client && !room.client.closed) {
        room.client.sendText(rawText);
      } else if (peer === room.client && room.host && !room.host.closed) {
        room.host.sendText(rawText);
      }
      return;
  }
}

function handlePeerDisconnect(peer) {
  if (peer === room.host) {
    log(`Host "${room.hostName}" disconnected. Clearing 1v1 room.`);
    const c = room.client;
    room.host = null;
    room.client = null;
    room.started = false;
    if (c && !c.closed) {
      c.sendJson({ type: 'peer_left', slot: 'host', reason: 'Host disconnected.' });
    }
  } else if (peer === room.client) {
    log(`Client "${room.clientName}" disconnected.`);
    room.client = null;
    room.started = false;
    if (room.host && !room.host.closed) {
      room.host.sendJson({ type: 'peer_left', slot: 'client', reason: 'Opponent disconnected.' });
    }
  }
}

// --- WebSocket HTTP Server (:7777) ---
const wsHttpServer = http.createServer((req, res) => {
  res.writeHead(200, { 'Content-Type': 'application/json', 'Access-Control-Allow-Origin': '*' });
  res.end(JSON.stringify({
    service: 'CombatStrike-LAN-1v1',
    wsPort: WS_PORT,
    hasHost: room.host !== null,
    playerCount: (room.host ? 1 : 0) + (room.client ? 1 : 0),
    lanIps: getLanIps()
  }));
});

wsHttpServer.on('upgrade', (req, socket) => {
  const key = req.headers['sec-websocket-key'];
  if (!key) {
    socket.destroy();
    return;
  }
  const accept = crypto.createHash('sha1').update(key + WS_GUID).digest('base64');
  const headers = [
    'HTTP/1.1 101 Switching Protocols',
    'Upgrade: websocket',
    'Connection: Upgrade',
    `Sec-WebSocket-Accept: ${accept}`,
    '',
    ''
  ].join('\r\n');
  socket.write(headers);

  const peer = new WsPeer(socket, req.socket.remoteAddress || 'unknown');
  peer.onMessage = handlePeerMessage;
  peer.onClose = handlePeerDisconnect;
});

// --- Static WebGL Fallback Server (:8080/game/) ---
function serveStaticWebGL(req, res) {
  const parsedUrl = new URL(req.url, `http://${req.headers.host || 'localhost'}`);
  const pathname = decodeURIComponent(parsedUrl.pathname);

  if (pathname === '/api/lan-info') {
    const ips = getLanIps();
    res.writeHead(200, { 'Content-Type': 'application/json', 'Access-Control-Allow-Origin': '*' });
    res.end(JSON.stringify({ lanIps: ips, wsPort: WS_PORT, httpPort: HTTP_PORT }));
    return;
  }

  if (pathname === '/' || pathname === '/game') {
    res.writeHead(302, { Location: '/game/' });
    res.end();
    return;
  }

  if (!pathname.startsWith('/game/')) {
    res.writeHead(404, { 'Content-Type': 'text/plain' });
    res.end('Not Found. Open /game/');
    return;
  }

  if (!fs.existsSync(WEBGL_DIR)) {
    res.writeHead(503, { 'Content-Type': 'text/plain; charset=utf-8' });
    res.end('WebGL build not found at Builds/WebGL. Build WebGL in Unity first.');
    return;
  }

  let relPath = pathname.substring('/game/'.length);
  if (!relPath || relPath.endsWith('/')) relPath += 'index.html';

  const safePath = path.normalize(relPath).replace(/^(\.\.[/\\])+/, '');
  const fullPath = path.join(WEBGL_DIR, safePath);
  if (!fullPath.startsWith(WEBGL_DIR) || !fs.existsSync(fullPath) || fs.statSync(fullPath).isDirectory()) {
    res.writeHead(404, { 'Content-Type': 'text/plain' });
    res.end('404 Not Found');
    return;
  }

  const ext = path.extname(fullPath).toLowerCase();
  const mime = MIME_TYPES[ext] || 'application/octet-stream';
  res.writeHead(200, {
    'Content-Type': mime,
    'Cache-Control': 'no-store, no-cache, must-revalidate, proxy-revalidate, max-age=0',
    'Pragma': 'no-cache',
    'Expires': '0',
    'Access-Control-Allow-Origin': '*'
  });
  fs.createReadStream(fullPath).pipe(res);
}

const staticServer = http.createServer(serveStaticWebGL);

wsHttpServer.listen(WS_PORT, '0.0.0.0', () => {
  const ips = getLanIps();
  const primaryIp = ips[0] || 'localhost';
  console.log('====================================================');
  console.log(' Combat Strike LAN 1v1 Server STARTED');
  console.log(` WebSocket Relay : ws://0.0.0.0:${WS_PORT} (LAN: ws://${primaryIp}:${WS_PORT})`);
  staticServer.listen(HTTP_PORT, '0.0.0.0', () => {
    console.log(` WebGL Fallback  : http://${primaryIp}:${HTTP_PORT}/game/`);
    if (fs.existsSync('/var/www/html/game')) {
      console.log(` Apache URL      : http://${primaryIp}/game/`);
    } else {
      console.log(` Apache Tip      : sudo ln -sfn "${WEBGL_DIR}" /var/www/html/game`);
    }
    console.log('====================================================');
  });
});

process.on('SIGINT', () => {
  console.log('\nShutting down LAN 1v1 Server...');
  wsHttpServer.close();
  staticServer.close();
  process.exit(0);
});
