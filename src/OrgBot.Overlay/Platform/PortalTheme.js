// The body of the portal theme script (see PortalThemeScript.cs, which wraps it and supplies css and id).
// The portal keeps its own layout, boxes, tabs and colours; only its blacks and dark greys become navy.
// It does that by recolouring the site's own stylesheets (so hover and selected states still work), plus any
// colours the site's scripts put on elements directly. Coloured things (labels, buttons, the site's blues) and
// light things (white buttons, text) are left exactly as the site has them.
// It follows the page as it changes (the portal is a React app). window.__orgbotTheme.off() puts everything back.
var T = window.__orgbotTheme;
if (!T) {
  T = window.__orgbotTheme = (function () {
    var active = false, observer = null;
    var sheets = new WeakSet(), ruleUndo = [], inlineUndo = new Map();

    // ---- colours --------------------------------------------------------------------------------------------------
    var NAMED = { black: [0, 0, 0], white: [255, 255, 255], gray: [128, 128, 128], grey: [128, 128, 128] };
    var TOKEN = /#(?:[0-9a-f]{8}|[0-9a-f]{6}|[0-9a-f]{3,4})\b|rgba?\([^)]*\)|\b(?:black|gr[ae]y)\b/gi;

    function parse(t) {
      var m, h;
      if (t[0] === '#') {
        h = t.slice(1);
        if (h.length <= 4) h = h.replace(/./g, '$&$&');
        return { r: parseInt(h.substr(0, 2), 16), g: parseInt(h.substr(2, 2), 16), b: parseInt(h.substr(4, 2), 16),
                 a: h.length === 8 ? parseInt(h.substr(6, 2), 16) / 255 : 1 };
      }
      if ((m = /rgba?\(([^)]*)\)/i.exec(t))) {
        var p = m[1].split(/[\s,\/]+/).filter(Boolean);
        if (p.length < 3 || p.some(function (x) { return /var|calc/i.test(x); })) return null;
        var n = function (x, max) { return /%$/.test(x) ? parseFloat(x) * max / 100 : parseFloat(x); };
        return { r: n(p[0], 255), g: n(p[1], 255), b: n(p[2], 255), a: p.length > 3 ? n(p[3], 1) : 1 };
      }
      var c = NAMED[t.toLowerCase()];
      return c ? { r: c[0], g: c[1], b: c[2], a: 1 } : null;
    }
    function hsl(c) {
      var r = c.r / 255, g = c.g / 255, b = c.b / 255, max = Math.max(r, g, b), min = Math.min(r, g, b);
      var l = (max + min) / 2, d = max - min;
      return { s: d < 0.0001 ? 0 : d / (1 - Math.abs(2 * l - 1)), l: l };
    }
    // Black and dark greys only: the same lightness, in navy. Anything with colour in it, or light, is left alone.
    function navy(c) {
      if (!c || c.a === 0) return null;
      var x = hsl(c);
      if (x.s > 0.12 || x.l > 0.3) return null; // mid greys (a grey button, the Chief label) stay grey
      var L = 0.075 + x.l * 0.8, S = Math.max(0.22, 0.5 - x.l * 0.7);
      return 'hsla(220, ' + Math.round(S * 100) + '%, ' + (L * 100).toFixed(1) + '%, ' + +c.a.toFixed(3) + ')';
    }
    function recolour(value) {
      var changed = false;
      var out = value.replace(TOKEN, function (t) {
        var n = navy(parse(t));
        if (n) { changed = true; return n; }
        return t;
      });
      return changed ? out : null;
    }
    // Text keeps its colour; only what's behind and around it changes.
    var KEEP = /^(color|fill|stroke|caret-color|text-decoration-color|-webkit-text-fill-color|column-rule-color)$/;

    // ---- the site's stylesheets -----------------------------------------------------------------------------------
    function rules(list) {
      Array.from(list || []).forEach(function (rule) {
        if (rule.style) {
          for (var i = 0; i < rule.style.length; i++) {
            var prop = rule.style[i];
            if (KEEP.test(prop)) continue;
            var value = rule.style.getPropertyValue(prop), next = value && recolour(value);
            if (next) {
              var prio = rule.style.getPropertyPriority(prop);
              ruleUndo.push([rule.style, prop, value, prio]);
              rule.style.setProperty(prop, next, prio);
            }
          }
        }
        if (rule.cssRules) rules(rule.cssRules); // @media, @supports, nesting
      });
    }
    function stylesheets() {
      Array.from(document.styleSheets).forEach(function (sheet) {
        if (sheets.has(sheet)) return;
        var list;
        try { list = sheet.cssRules; } catch (e) { return; } // another site's stylesheet (fonts): can't be read
        sheets.add(sheet);
        rules(list);
      });
    }

    // ---- colours the site's scripts set on elements ---------------------------------------------------------------
    function inline(el) {
      if (!el.style || !el.style.length) return;
      for (var i = 0; i < el.style.length; i++) {
        var prop = el.style[i];
        if (KEEP.test(prop)) continue;
        var value = el.style.getPropertyValue(prop), next = value && recolour(value);
        if (next) {
          var undo = inlineUndo.get(el) || {};
          if (!(prop in undo)) undo[prop] = [value, el.style.getPropertyPriority(prop)];
          inlineUndo.set(el, undo);
          el.style.setProperty(prop, next, el.style.getPropertyPriority(prop));
        }
      }
    }
    function elements(root) {
      if (root.nodeType !== 1) return;
      inline(root);
      root.querySelectorAll('[style]').forEach(inline);
    }

    // ---- following the page ---------------------------------------------------------------------------------------
    var queued = false;
    function soon() {
      if (queued) return;
      queued = true;
      requestAnimationFrame(function () { queued = false; if (active) { put(); stylesheets(); } });
    }
    function put() { // the few rules of our own (the page behind the site, scroll bars)
      var parent = document.head || document.documentElement;
      if (!parent || document.getElementById(id)) return; // nothing to put it in yet, or already there
      var s = document.createElement('style');
      s.id = id;
      s.textContent = css;
      parent.appendChild(s);
    }
    function changed(list) {
      list.forEach(function (c) {
        if (c.type === 'attributes') { inline(c.target); return; }
        c.addedNodes.forEach(function (n) {
          if (n.nodeType !== 1) return;
          if (n.tagName === 'LINK') n.addEventListener('load', soon);
          if (n.tagName === 'STYLE' || n.tagName === 'LINK') soon();
          else elements(n);
        });
      });
      if (observer) observer.takeRecords(); // our own changes: nothing to react to
    }
    function everything() { put(); stylesheets(); if (document.body) elements(document.body); }

    return {
      on: function () {
        if (active) return;
        active = true;
        put();
        observer = new MutationObserver(changed);
        observer.observe(document, { // the document itself: there may be no <html> yet
           childList: true, subtree: true, attributes: true, attributeFilter: ['style'] });
        if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', everything);
        everything();
        window.addEventListener('load', everything);
      },
      off: function () {
        active = false;
        if (observer) { observer.disconnect(); observer = null; }
        ruleUndo.splice(0).reverse().forEach(function (u) { u[0].setProperty(u[1], u[2], u[3]); });
        inlineUndo.forEach(function (undo, el) {
          for (var prop in undo) el.style.setProperty(prop, undo[prop][0], undo[prop][1]);
        });
        inlineUndo.clear();
        sheets = new WeakSet();
        var s = document.getElementById(id);
        if (s) s.remove();
      }
    };
  })();
}
T.on();
