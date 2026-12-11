using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Jint;

namespace Mindweave.Infrastructure.Tests.Share;

/// <summary>
/// Runs a shared file's own script (the last plain <c>&lt;script&gt;</c>) on a small stand-in for a browser's document, and
/// says what it put on the page. The stand-in has only what the page uses; a selector it does not know is an error. Its
/// lists are a browser's, not arrays: an <c>HTMLCollection</c> and a <c>NodeList</c> have no <c>map</c>, and the first no
/// <c>forEach</c>, so a script that treats them as arrays fails here as it does for a reader.
/// </summary>
internal static partial class PageScript
{
    public static JsonElement Run(string html)
    {
        var engine = new Engine(o => o.Culture(CultureInfo.GetCultureInfo("en-GB")).LocalTimeZone(TimeZoneInfo.Utc).TimeoutInterval(TimeSpan.FromSeconds(10)));
        engine.SetValue("html", html);
        engine.Execute(Document);
        engine.Execute(Script().Matches(html)[^1].Groups[1].Value);
        using var drawn = JsonDocument.Parse(engine.Evaluate(Drawn).AsString());
        return drawn.RootElement.Clone();
    }

    /// <summary>The page, its data blocks as the browser would give their text, and what the script asks of the browser.</summary>
    private const string Document = """
        (() => {
          const camel = s => s.replace(/-(\w)/g, (_, c) => c.toUpperCase());
          class Text { constructor(t) { this.textContent = String(t); this.parentElement = null; } }
          class HTMLCollection {
            constructor(items) { items.forEach((e, i) => { this[i] = e; }); this.length = items.length; }
            item(i) { return this[i] ?? null; }
            *[Symbol.iterator]() { for (let i = 0; i < this.length; i++) yield this[i]; }
          }
          class NodeList extends HTMLCollection { forEach(f, that) { for (let i = 0; i < this.length; i++) f.call(that, this[i], i, this); } }
          class Element {
            constructor(tag, html) {
              this.localName = tag; this.tagName = html ? tag.toUpperCase() : tag;
              this.attributes = new Map(); this.nodes = []; this.parentElement = null;
              this.listeners = {}; this.style = {}; this.dataset = {}; this.scrollLeft = 0; this.offsetWidth = 0;
              const names = this.classNames = new Set();
              this.classList = { add: n => names.add(n), remove: n => names.delete(n), contains: n => names.has(n),
                toggle: (n, on = !names.has(n)) => (on ? names.add(n) : names.delete(n), on) };
            }
            setAttribute(k, v) {
              v = String(v); this.attributes.set(k, v);
              if (k === "class") { this.classNames.clear(); for (const n of v.split(/\s+/)) if (n) this.classNames.add(n); }
              if (k.startsWith("data-")) this.dataset[camel(k.slice(5))] = v;
            }
            getAttribute(k) { return this.attributes.get(k) ?? null; }
            addEventListener(type, f) { (this.listeners[type] ??= []).push(f); }
            append(...kids) {
              for (const k of kids) {
                const n = typeof k === "object" ? k : new Text(k);
                if (n.parentElement) n.parentElement.nodes.splice(n.parentElement.nodes.indexOf(n), 1);
                n.parentElement = this; this.nodes.push(n);
              }
            }
            replaceChildren(...kids) { for (const n of this.nodes) n.parentElement = null; this.nodes = []; this.append(...kids); }
            get childNodes() { return new NodeList(this.nodes); }
            get children() { return new HTMLCollection(this.nodes.filter(n => n instanceof Element)); }
            get textContent() { return this.nodes.map(n => n.textContent).join(""); }
            set textContent(t) { this.replaceChildren(String(t)); }
            focus() {} scrollIntoView() {}
            getBoundingClientRect() { return { left: 0, right: 0, top: 0, bottom: 0, width: 0, height: 0 }; }
            matches(selector) {
              if (selector.includes(",")) return selector.split(",").some(s => this.matches(s.trim()));
              const m = /^([\w-]*)((?:\.[\w-]+)*)((?:\[[\w-]+(?:="[^"]*")?\])*)$/.exec(selector);
              if (!m) throw new Error("The stand-in document has no selector " + selector);
              if (m[1] && m[1] !== this.localName) return false;
              for (const c of m[2].split(".").slice(1)) if (!this.classNames.has(c)) return false;
              for (const [, k, v] of m[3].matchAll(/\[([\w-]+)(?:="([^"]*)")?\]/g))
                if (v === undefined ? !this.attributes.has(k) : this.getAttribute(k) !== v) return false;
              return true;
            }
            querySelectorAll(selector) {
              const found = [], walk = e => { for (const c of e.children) { if (c.matches(selector)) found.push(c); walk(c); } };
              walk(this);
              return new NodeList(found);
            }
            querySelector(selector) { return this.querySelectorAll(selector)[0] ?? null; }
            closest(selector) { for (let e = this; e; e = e.parentElement) if (e.matches(selector)) return e; return null; }
          }
          const root = new Element("html", true), body = new Element("body", true), ids = new Map();
          root.append(body);
          const add = (tag, id) => { const e = new Element(tag, true); e.setAttribute("id", id); body.append(e); ids.set(id, e); return e; };
          for (const [, id, text] of html.matchAll(/<script type="application\/json" id="([\w-]+)">([\s\S]*?)<\/script>/g)) add("script", id).textContent = text;
          add("div", "page");
          globalThis.document = { documentElement: root, body, title: "", getElementById: id => ids.get(id) ?? null,
            createElement: t => new Element(t, true), createElementNS: (ns, t) => new Element(t, false), createTextNode: t => new Text(t),
            querySelectorAll: s => root.querySelectorAll(s), querySelector: s => root.querySelector(s) };
          globalThis.matchMedia = () => ({ matches: false, addEventListener() {} });
          globalThis.navigator = { language: "en-GB" };
        })();
        """;

    /// <summary>
    /// What a reader sees first: the header, the picture, the outline and, in a share with content, the conversation being
    /// read with its citation links and branch marks.
    /// </summary>
    private const string Drawn = """
        (() => {
          const page = document.getElementById("page"), all = s => Array.from(page.querySelectorAll(s)), text = s => all(s).map(e => e.textContent);
          return JSON.stringify({
            title: document.title, theme: document.documentElement.dataset.theme ?? null,
            heading: text("h1"), facts: text("div.facts"),
            dots: all("circle.dot").map(e => e.getAttribute("aria-label")), edges: all("path.edge").map(e => e.getAttribute("class")),
            outline: text("ul.outline").length ? Array.from(all("ul.outline")[0].querySelectorAll("span.t"), e => e.textContent) : [],
            reading: text("h3"), answers: text("div.md").length, questions: text("div.q"),
            cites: all("button.c").map(e => e.getAttribute("title")), marks: all("mark").map(e => e.getAttribute("title")),
          });
        })()
        """;

    [GeneratedRegex("<script>(.*?)</script>", RegexOptions.Singleline)]
    private static partial Regex Script();
}
