"use strict";
// Sayfadaki örnek panel. Girilenler yalnız bu sekmede durur, hiçbir yere gönderilmez.
const T = JSON.parse(document.getElementById("metin").textContent);
const $ = (s) => document.querySelector(s);
const FIRST = 8, LAST = 22, DAY = 86400000;
const now = new Date();
const today = new Date(now.getFullYear(), now.getMonth(), now.getDate(), 12);
const addDays = (d, n) => { const r = new Date(d); r.setDate(r.getDate() + n); return r; };
const between = (a, b) => Math.round((b - a) / DAY);
const format = (d, o) => new Intl.DateTimeFormat(T.locale, o).format(d);
const clock = (m) => `${String(Math.floor(m / 60)).padStart(2, "0")}:${String(m % 60).padStart(2, "0")}`;

const monday = addDays(today, -((today.getDay() + 6) % 7));
const events = T.events.map(([day, from, to, title, color]) => ({ date: addDays(monday, day), from, to, title, color }));
const narrow = matchMedia("(max-width:820px)");

function draw(added) {
  const count = narrow.matches ? 3 : 7;
  let start = narrow.matches ? today : monday;
  if (added && (between(start, added.date) < 0 || between(start, added.date) >= count)) {
    start = narrow.matches ? added.date : addDays(added.date, -((added.date.getDay() + 6) % 7));
  }
  const last = addDays(start, count - 1);
  $(".hafta>p").textContent = `${format(start, { day: "numeric", month: "short" })} – ${format(last, { day: "numeric", month: "short" })}`;
  const days = $(".gunler"), hours = $(".saatler");
  days.replaceChildren(document.createElement("span"));
  hours.replaceChildren();
  days.style.setProperty("--gun", count);
  hours.style.setProperty("--gun", count);
  for (let h = FIRST; h <= LAST; h += 2) {
    const line = document.createElement("div");
    line.className = "cizgi";
    line.dataset.saat = clock(h * 60);
    line.style.top = `${(h - FIRST) / (LAST - FIRST) * 100}%`;
    hours.append(line);
  }
  for (let i = 0; i < count; i++) {
    const date = addDays(start, i);
    const head = document.createElement("span");
    head.append(format(date, { weekday: "short" }) + " ");
    const number = document.createElement(between(today, date) === 0 ? "b" : "span");
    number.textContent = date.getDate();
    head.append(number);
    days.append(head);
    const column = document.createElement("div");
    column.className = "sutun";
    column.style.gridColumn = i + 2;
    for (const e of events.filter((e) => between(date, e.date) === 0)) {
      const block = document.createElement("div");
      block.className = `kayit ${e.color}${e.to - e.from <= 90 ? " kisa" : ""}${e === added ? " yeni" : ""}`;
      const from = Math.max(e.from, FIRST * 60), to = Math.min(e.to, LAST * 60);
      const at = Math.min(from, LAST * 60 - 45);
      block.style.top = `${(at - FIRST * 60) / ((LAST - FIRST) * 60) * 100}%`;
      block.style.height = `${Math.max(to - at, 45) / ((LAST - FIRST) * 60) * 100}%`;
      block.textContent = e.title;
      block.title = `${e.title}, ${clock(e.from)}–${clock(e.to)}`;
      column.append(block);
    }
    hours.append(column);
  }
}

// Uygulamadaki hızlı eklemenin küçük bir örneği; iki dili de anlar.
const WORDS = {
  today: 0, "bugün": 0, tomorrow: 1, "yarın": 1,
  monday: "1", tuesday: "2", wednesday: "3", thursday: "4", friday: "5", saturday: "6", sunday: "0",
  pazartesi: "1", "salı": "2", "çarşamba": "3", "perşembe": "4", cuma: "5", cumartesi: "6", pazar: "0",
};
const TIME = String.raw`(\d{1,2})(?:[:.](\d{2}))?\s*(am|pm)?`;
const RANGE = new RegExp(String.raw`(?:^|\s)(?:from\s+|at\s+|saat\s+)?${TIME}(?:\s*(?:-|–|to)\s*${TIME})?(?=\s|$)`, "i");

function minutes(h, m, half) {
  h = Number(h); m = Number(m || 0);
  if (h > 23 || m > 59 || (half && (h < 1 || h > 12))) return null;
  if (half) h = h % 12 + (half.toLowerCase() === "pm" ? 12 : 0);
  return h * 60 + m;
}

function parse(text) {
  let rest = ` ${text.trim()} `, date = null, from = null, to = null;
  for (const [word, value] of Object.entries(WORDS)) {
    const found = new RegExp(`(?:^|\\s)(?:on\\s+)?${word}(?:\\s+günü)?(?=\\s)`, "iu").exec(rest);
    if (found) {
      const ahead = typeof value === "number" ? value : (Number(value) - today.getDay() + 7) % 7;
      date = addDays(today, ahead);
      rest = rest.replace(found[0], " ");
      break;
    }
  }
  const time = RANGE.exec(rest);
  // Tek başına bir sayı saat değildir: "5 elma al".
  if (time && (time[2] || time[3] || time[4] || /at|saat|from/i.test(time[0]))) {
    const half = time[3] || (time[4] && time[6]);
    from = minutes(time[1], time[2], half);
    to = time[4] ? minutes(time[4], time[5], time[6] || time[3]) : from === null ? null : from + 60;
    if (from !== null && to !== null && to > from) rest = rest.replace(time[0], " "); else from = to = null;
  }
  const title = rest.replace(/\s+/g, " ").trim();
  if (!title) return null;
  const name = title[0].toLocaleUpperCase(T.locale) + title.slice(1);
  return from === null ? { task: true, title: name, date } : { title: name, date: date || today, from, to, color: "ada" };
}

const field = $("#satir"), preview = $(".ekle output");
function show() {
  const item = parse(field.value);
  const day = item && item.date ? format(item.date, { weekday: "long", day: "numeric", month: "long" }) : "";
  preview.textContent = !item ? T.hint : item.task
    ? `${T.task}: ${item.title}${day ? `, ${day}` : ""}`
    : `${T.event}: ${item.title}, ${day}, ${clock(item.from)}–${clock(item.to)}`;
  return item;
}
function addTask(title, done) {
  const label = document.createElement("label"), box = document.createElement("input"), text = document.createElement("span");
  box.type = "checkbox"; box.checked = done; text.textContent = title;
  label.append(box, text);
  return label;
}
function add() {
  const item = show();
  if (!item) { field.focus(); return; }
  if (item.task) $(".liste").prepend(addTask(item.title, false));
  else { events.push(item); draw(item); }
  field.value = "";
  preview.textContent = `${T.added}: ${item.title}`;
}
T.tasks.forEach(([title, done]) => $(".liste").append(addTask(title, done)));
$(".ekle").addEventListener("submit", (e) => { e.preventDefault(); add(); });
field.addEventListener("input", show);
narrow.addEventListener("change", () => draw());
draw();
preview.textContent = T.hint;

// Açılışta bir kez örnek satırı yazar. Ziyaretçi dokunursa hemen bırakır.
if (!matchMedia("(prefers-reduced-motion:reduce)").matches) {
  let stopped = false, i = 0;
  const stop = () => { if (!stopped) { stopped = true; field.value = ""; preview.textContent = T.hint; } };
  field.addEventListener("focus", stop, { once: true });
  const type = () => {
    if (stopped) return;
    if (i < T.example.length) { field.value = T.example.slice(0, ++i); show(); setTimeout(type, 55); }
    else setTimeout(() => { if (!stopped) { stopped = true; add(); } }, 1100);
  };
  setTimeout(type, 1400);
}

document.querySelectorAll(".temalar input").forEach((r) => r.addEventListener("change", () => {
  const image = $("#tema");
  image.src = r.dataset.img;
  image.alt = r.dataset.alt;
}));

// Ziyaretçinin sistemi öne alınır; iki düğme de kalır.
if (/Mac/.test(navigator.platform) && !navigator.maxTouchPoints) {
  const [first, second] = document.querySelectorAll(".baslik .dugme");
  first.before(second);
  second.classList.add("dolu");
  first.classList.remove("dolu");
}
