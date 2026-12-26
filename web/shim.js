// Cat cursor Lite - WebView2 shim: exposes the same window.catAPI that the Electron preload provided.
// Injected with AddScriptToExecuteOnDocumentCreatedAsync, so it runs before overlay.js.
(function () {
  'use strict';
  var map = {};
  window.catAPI = {
    onPointer: function (cb) { map['cc:pointer'] = cb; },
    onLeave: function (cb) { map['cc:leave'] = cb; },
    onPress: function (cb) { map['cc:press'] = cb; },
    onScroll: function (cb) { map['cc:scroll'] = cb; },
    onMeow: function (cb) { map['cc:meow'] = cb; },
    onConfig: function (cb) { map['cc:config'] = cb; },
    onTug: function (cb) { map['cc:tug'] = cb; }
  };

  if (window.chrome && window.chrome.webview) {
    window.chrome.webview.addEventListener('message', function (e) {
      var m = e.data;
      if (!m || !m.ch) return;
      var cb = map[m.ch];
      if (cb) {
        try { cb(m.data); } catch (err) { /* keep the cat drawing */ }
      }
    });
  }

  // Forward console output to the host (debugging).
  var origLog = console.log;
  console.log = function () {
    try {
      var parts = [];
      for (var i = 0; i < arguments.length; i++) parts.push(String(arguments[i]));
      window.chrome.webview.postMessage({ ch: 'log', data: parts.join(' ') });
    } catch (e) { }
    if (origLog) origLog.apply(console, arguments);
  };
  // Report the real viewport metrics once so the host log can show how WebView2 laid out the page.
  function probe() {
    try {
      window.chrome.webview.postMessage({ ch: 'probe', data: window.innerWidth + 'x' + window.innerHeight + ' dpr=' + window.devicePixelRatio + ' screen=' + window.screen.width + 'x' + window.screen.height });
    } catch (e) { }
  }
  if (document.readyState === 'complete' || document.readyState === 'interactive') setTimeout(probe, 0);
  else window.addEventListener('DOMContentLoaded', function () { setTimeout(probe, 0); });

  window.addEventListener('error', function (ev) {
    try { console.log('[js-error] ' + ev.message + ' @' + ev.lineno + ':' + ev.colno); } catch (e) { }
  });
})();
