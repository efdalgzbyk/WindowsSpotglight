(() => {
  "use strict";

  const CATEGORIES = ["minimal", "glass", "neon", "anime", "cars", "gaming", "light", "custom"];
  const FILTER_CATEGORIES = ["all", "minimal", "neon", "anime", "cars", "gaming", "light"];
  const FONT_FAMILIES = ["Segoe UI Variable Text", "Inter", "Cascadia Code", "JetBrains Mono", "Consolas"];
  const IMAGE_FITS = ["uniformToFill", "uniform", "fill"];
  const ICONS = ["search", "sparkle", "terminal", "bolt", "command", "none"];
  const SELECTION_STYLES = ["leftBar", "filledPill", "glowOutline", "minimal"];
  const BADGE_STYLES = ["pill", "outline", "dot", "hidden"];
  const ANIMATIONS = ["none", "fade", "slideDown", "scalePop"];
  const MAX_THEME_BYTES = 10 * 1024 * 1024;
  const URL_THEME_LIMIT = 6000;

  const clone = (value) => JSON.parse(JSON.stringify(value));
  const byId = (id) => document.getElementById(id);
  const slugify = (text) => text.toLowerCase().normalize("NFKD").replace(/[\u0300-\u036f]/g, "")
    .replace(/[^a-z0-9]+/g, "-").replace(/^-|-$/g, "").slice(0, 48) || "custom-theme";

  const defaultTheme = {
    schemaVersion: 1,
    id: "custom-theme",
    name: "Custom Theme",
    author: "WinSpotlight",
    category: "custom",
    layout: {
      mode: "unified", width: 640, searchBarHeight: 58, cornerRadius: 16,
      resultsCornerRadius: 16, detachedGap: 12, borderThickness: 1, itemHeight: 52
    },
    surface: {
      backgroundStart: "#1C1F1B", backgroundEnd: "#111411", backgroundAngle: 140,
      opacity: 0.96, backgroundImage: "", backgroundImageOpacity: 0.68,
      backgroundImageOverlayColor: "#080A10", backgroundImageOverlayOpacity: 0.48,
      backgroundImageStretch: "uniformToFill", backgroundImageBlur: 0,
      borderStart: "#7D8B70", borderEnd: "#343D31", borderAngle: 135,
      dividerColor: "#383A36", footerBackground: "#0D100D",
      enableAcrylicBlur: false, shadowColor: "#000000", shadowBlur: 28, shadowOpacity: 0.45
    },
    colors: {
      primaryText: "#F3F4ED", secondaryText: "#C0C5BA", mutedText: "#A4A99E",
      accent: "#C9F36A", itemHover: "#1C1F1B", itemSelected: "#C9F36A",
      itemSelectedBorder: "#C9F36A", keycapBackground: "#111411",
      keycapBorder: "#464941", keycapText: "#C6CBC0"
    },
    typography: {
      fontFamily: "Segoe UI Variable Text", searchFontSize: 18, titleFontSize: 13,
      subtitleFontSize: 10, placeholder: "Search apps, files, math, or /commands..."
    },
    components: {
      searchIcon: "search", selectionStyle: "leftBar", badgeStyle: "pill",
      showFooter: true, highlightMatches: true
    },
    motion: { openAnimation: "fade", durationMs: 180 }
  };

  const merge = (base, overrides) => {
    const result = clone(base);
    Object.keys(overrides).forEach((key) => {
      if (overrides[key] && typeof overrides[key] === "object" && !Array.isArray(overrides[key])) {
        result[key] = merge(result[key], overrides[key]);
      } else {
        result[key] = overrides[key];
      }
    });
    return result;
  };

  const makePreset = (name, category, overrides = {}) => {
    const theme = merge(defaultTheme, overrides);
    theme.id = slugify(name);
    theme.name = name;
    theme.category = category;
    return theme;
  };

  const PRESETS = [
    makePreset("macOS Midnight Glass", "glass", {
      layout: { mode: "unified", cornerRadius: 16, resultsCornerRadius: 16 },
      surface: {
        backgroundStart: "#20212A", backgroundEnd: "#15161D", opacity: 0.91,
        backgroundAngle: 145, borderStart: "#6F719A", borderEnd: "#38394E",
        borderAngle: 135, enableAcrylicBlur: true, shadowBlur: 30, shadowOpacity: 0.5
      },
      colors: {
        accent: "#8585FF", itemSelected: "#8585FF", itemSelectedBorder: "#8585FF",
        keycapText: "#C9C9E8"
      },
      components: { selectionStyle: "leftBar" }
    }),
    makePreset("Arc Detached Floating", "neon", {
      layout: { mode: "detached", cornerRadius: 22, resultsCornerRadius: 22, detachedGap: 12 },
      surface: {
        backgroundStart: "#1A1A2E", backgroundEnd: "#111322", borderStart: "#9E7CFF",
        borderEnd: "#56D6D0", shadowColor: "#785BFF", shadowBlur: 42, shadowOpacity: 0.58
      },
      colors: { accent: "#B29AFF", itemSelected: "#9A78FF", itemSelectedBorder: "#B29AFF" },
      components: { searchIcon: "sparkle", selectionStyle: "filledPill" }
    }),
    makePreset("Cyberpunk Neon Rim", "neon", {
      layout: { mode: "unified", cornerRadius: 10, resultsCornerRadius: 10 },
      surface: {
        backgroundStart: "#15111D", backgroundEnd: "#0D1318", borderStart: "#FF3F9B",
        borderEnd: "#34E9F1", borderAngle: 35, shadowColor: "#E82DA0",
        shadowBlur: 38, shadowOpacity: 0.62
      },
      colors: { accent: "#FF58B5", itemSelected: "#FF3F9B", itemSelectedBorder: "#35E8F0" },
      components: { searchIcon: "bolt", selectionStyle: "glowOutline", badgeStyle: "outline" }
    }),
    makePreset("Terminal Mono Pill", "minimal", {
      layout: { mode: "detached", cornerRadius: 26, resultsCornerRadius: 18, detachedGap: 10 },
      surface: {
        backgroundStart: "#111914", backgroundEnd: "#0C110E", borderStart: "#376B48",
        borderEnd: "#223D2C", shadowColor: "#1CAD5A", shadowBlur: 24, shadowOpacity: 0.28
      },
      colors: { primaryText: "#D4F5DE", secondaryText: "#A4C4AC", mutedText: "#7E9E85", accent: "#63E88C", itemSelected: "#56DD79", itemSelectedBorder: "#63E88C" },
      typography: { fontFamily: "Cascadia Code", searchFontSize: 16 },
      components: { searchIcon: "terminal", selectionStyle: "filledPill", badgeStyle: "dot" }
    }),
    makePreset("Frosted Paper Light", "light", {
      layout: { mode: "unified", cornerRadius: 16, resultsCornerRadius: 16 },
      surface: {
        backgroundStart: "#FFFFFF", backgroundEnd: "#EFF2EE", opacity: 0.94,
        borderStart: "#FFFFFF", borderEnd: "#C9D0C8", dividerColor: "#263326",
        footerBackground: "#E7EBE6", shadowColor: "#39483A", shadowBlur: 28, shadowOpacity: 0.2
      },
      colors: {
        primaryText: "#202820", secondaryText: "#4F5C51", mutedText: "#748075",
        accent: "#527B24", itemHover: "#E8ECE7", itemSelected: "#7BAE3B",
        itemSelectedBorder: "#6E9C32", keycapBackground: "#E8ECE7",
        keycapBorder: "#BBC5BA", keycapText: "#404A40"
      },
      components: { selectionStyle: "filledPill" }
    }),
    makePreset("Nord Sharp Minimal", "minimal", {
      layout: { mode: "unified", cornerRadius: 4, resultsCornerRadius: 4, borderThickness: 1 },
      surface: {
        backgroundStart: "#2E3440", backgroundEnd: "#242933", borderStart: "#4C566A",
        borderEnd: "#3B4252", dividerColor: "#D8DEE9", footerBackground: "#292E39"
      },
      colors: {
        primaryText: "#ECEFF4", secondaryText: "#D8DEE9", mutedText: "#AAB4C5",
        accent: "#88C0D0", itemSelected: "#88C0D0", itemSelectedBorder: "#88C0D0"
      },
      components: { selectionStyle: "minimal", badgeStyle: "dot" }
    }),
    makePreset("Tokyo Rain — Anime", "anime", {
      layout: { mode: "detached", cornerRadius: 18, resultsCornerRadius: 18, detachedGap: 10 },
      surface: {
        backgroundStart: "#171224", backgroundEnd: "#101522", backgroundImageOpacity: 0.58,
        backgroundImageOverlayColor: "#100B1A", backgroundImageOverlayOpacity: 0.66,
        backgroundImageBlur: 3, borderStart: "#FF5AA6", borderEnd: "#8177FF",
        shadowColor: "#D640A1", shadowBlur: 40, shadowOpacity: 0.58
      },
      colors: { accent: "#FF78B8", itemSelected: "#FF57AF", itemSelectedBorder: "#B18BFF" },
      components: { searchIcon: "sparkle", selectionStyle: "glowOutline", badgeStyle: "outline" }
    }),
    makePreset("Midnight JDM — Cars", "cars", {
      layout: { mode: "unified", cornerRadius: 12, resultsCornerRadius: 12 },
      surface: {
        backgroundStart: "#111820", backgroundEnd: "#0B1016", backgroundImageOpacity: 0.55,
        backgroundImageOverlayColor: "#071018", backgroundImageOverlayOpacity: 0.7,
        backgroundImageBlur: 2, borderStart: "#48D9E7", borderEnd: "#FC4E69",
        borderAngle: 35, shadowColor: "#1FC3DC", shadowBlur: 38, shadowOpacity: 0.58
      },
      colors: { accent: "#55E1ED", itemSelected: "#39C9E5", itemSelectedBorder: "#FC627B" },
      components: { searchIcon: "bolt", selectionStyle: "glowOutline", badgeStyle: "outline" }
    }),
    makePreset("Obsidian Rift — Gaming", "gaming", {
      layout: { mode: "detached", cornerRadius: 20, resultsCornerRadius: 18, detachedGap: 11 },
      surface: {
        backgroundStart: "#191322", backgroundEnd: "#0E111B", backgroundImageOpacity: 0.62,
        backgroundImageOverlayColor: "#0B0914", backgroundImageOverlayOpacity: 0.68,
        backgroundImageBlur: 4, borderStart: "#9C70FF", borderEnd: "#37E3D0",
        shadowColor: "#8047F5", shadowBlur: 44, shadowOpacity: 0.62
      },
      colors: { accent: "#B091FF", itemSelected: "#875EFF", itemSelectedBorder: "#44E7D4" },
      components: { searchIcon: "bolt", selectionStyle: "glowOutline", badgeStyle: "pill" }
    })
  ];

  const THEME_SHAPE = {
    root: ["schemaVersion", "id", "name", "author", "category", "layout", "surface", "colors", "typography", "components", "motion"],
    layout: ["mode", "width", "searchBarHeight", "cornerRadius", "resultsCornerRadius", "detachedGap", "borderThickness", "itemHeight"],
    surface: ["backgroundStart", "backgroundEnd", "backgroundAngle", "opacity", "backgroundImage", "backgroundImageOpacity", "backgroundImageOverlayColor", "backgroundImageOverlayOpacity", "backgroundImageStretch", "backgroundImageBlur", "borderStart", "borderEnd", "borderAngle", "dividerColor", "footerBackground", "enableAcrylicBlur", "shadowColor", "shadowBlur", "shadowOpacity"],
    colors: ["primaryText", "secondaryText", "mutedText", "accent", "itemHover", "itemSelected", "itemSelectedBorder", "keycapBackground", "keycapBorder", "keycapText"],
    typography: ["fontFamily", "searchFontSize", "titleFontSize", "subtitleFontSize", "placeholder"],
    components: ["searchIcon", "selectionStyle", "badgeStyle", "showFooter", "highlightMatches"],
    motion: ["openAnimation", "durationMs"]
  };

  function exactKeys(value, expected, label) {
    if (!value || typeof value !== "object" || Array.isArray(value)) throw new Error(`${label} must be an object.`);
    const actual = Object.keys(value).sort();
    const required = expected.slice().sort();
    if (actual.length !== required.length || actual.some((key, index) => key !== required[index])) {
      throw new Error(`${label} does not match the .wstheme schema.`);
    }
  }

  function inRange(value, min, max, label) {
    if (typeof value !== "number" || !Number.isFinite(value) || value < min || value > max) {
      throw new Error(`${label} must be between ${min} and ${max}.`);
    }
  }

  function isColor(value) {
    return typeof value === "string" && /^#[0-9a-fA-F]{6}$/.test(value);
  }

  function validateTheme(theme) {
    exactKeys(theme, THEME_SHAPE.root, "Theme");
    if (theme.schemaVersion !== 1) throw new Error("Unsupported .wstheme schemaVersion.");
    if (typeof theme.id !== "string" || !/^[a-z0-9]+(?:-[a-z0-9]+)*$/.test(theme.id) || theme.id.length > 64) throw new Error("Theme id must be a lowercase slug.");
    if (typeof theme.name !== "string" || !theme.name.trim() || theme.name.length > 60) throw new Error("Theme name must contain 1–60 characters.");
    if (typeof theme.author !== "string" || !theme.author.trim() || theme.author.length > 40) throw new Error("Theme author must contain 1–40 characters.");
    if (!CATEGORIES.includes(theme.category)) throw new Error("Invalid theme category.");

    exactKeys(theme.layout, THEME_SHAPE.layout, "layout");
    if (!["unified", "detached"].includes(theme.layout.mode)) throw new Error("Invalid layout mode.");
    [["width", 500, 860], ["searchBarHeight", 46, 74], ["cornerRadius", 0, 32], ["resultsCornerRadius", 0, 28], ["detachedGap", 6, 20], ["borderThickness", 0, 3], ["itemHeight", 46, 64]].forEach(([key, min, max]) => inRange(theme.layout[key], min, max, `layout.${key}`));

    exactKeys(theme.surface, THEME_SHAPE.surface, "surface");
    ["backgroundStart", "backgroundEnd", "backgroundImageOverlayColor", "borderStart", "borderEnd", "dividerColor", "footerBackground", "shadowColor"].forEach((key) => {
      if (!isColor(theme.surface[key])) throw new Error(`surface.${key} must be a hex color.`);
    });
    [["backgroundAngle", 0, 360], ["opacity", 0.6, 1], ["backgroundImageOpacity", 0, 1], ["backgroundImageOverlayOpacity", 0, 0.95], ["backgroundImageBlur", 0, 20], ["borderAngle", 0, 360], ["shadowBlur", 0, 48], ["shadowOpacity", 0, 0.85]].forEach(([key, min, max]) => inRange(theme.surface[key], min, max, `surface.${key}`));
    if (typeof theme.surface.backgroundImage !== "string") throw new Error("surface.backgroundImage must be a string.");
    if (theme.surface.backgroundImage && !isAllowedImage(theme.surface.backgroundImage)) throw new Error("Background images must use HTTPS or a JPEG/WebP data URL.");
    if (theme.surface.backgroundImage.length > 10 * 1024 * 1024) throw new Error("Embedded image is too large to import.");
    if (!IMAGE_FITS.includes(theme.surface.backgroundImageStretch)) throw new Error("Invalid background image fit.");
    if (typeof theme.surface.enableAcrylicBlur !== "boolean") throw new Error("surface.enableAcrylicBlur must be boolean.");

    exactKeys(theme.colors, THEME_SHAPE.colors, "colors");
    THEME_SHAPE.colors.forEach((key) => { if (!isColor(theme.colors[key])) throw new Error(`colors.${key} must be a hex color.`); });
    exactKeys(theme.typography, THEME_SHAPE.typography, "typography");
    if (!FONT_FAMILIES.includes(theme.typography.fontFamily)) throw new Error("Unsupported font family.");
    [["searchFontSize", 15, 24], ["titleFontSize", 12, 17], ["subtitleFontSize", 10, 14]].forEach(([key, min, max]) => inRange(theme.typography[key], min, max, `typography.${key}`));
    if (typeof theme.typography.placeholder !== "string" || theme.typography.placeholder.length > 80) throw new Error("Placeholder must be at most 80 characters.");

    exactKeys(theme.components, THEME_SHAPE.components, "components");
    if (!ICONS.includes(theme.components.searchIcon) || !SELECTION_STYLES.includes(theme.components.selectionStyle) || !BADGE_STYLES.includes(theme.components.badgeStyle)) throw new Error("Invalid component style.");
    if (typeof theme.components.showFooter !== "boolean" || typeof theme.components.highlightMatches !== "boolean") throw new Error("Component visibility options must be boolean.");
    exactKeys(theme.motion, THEME_SHAPE.motion, "motion");
    if (!ANIMATIONS.includes(theme.motion.openAnimation)) throw new Error("Invalid open animation.");
    inRange(theme.motion.durationMs, 60, 250, "motion.durationMs");
    return theme;
  }

  function isAllowedImage(value) {
    if (value.startsWith("https://")) {
      try {
        const url = new URL(value);
        return url.protocol === "https:" && !url.username && !url.password;
      } catch { return false; }
    }
    return /^data:image\/(?:jpeg|webp);base64,[A-Za-z0-9+/]+={0,2}$/.test(value);
  }

  function confirmRemoteImage(imageUrl) {
    if (!imageUrl.startsWith("https://")) return true;
    const url = new URL(imageUrl);
    return window.confirm(`Load this theme's image from ${url.hostname}? That host receives a request and may see your IP address. Referrer information is not sent.`);
  }

  function getPath(target, path) {
    return path.split(".").reduce((value, key) => value[key], target);
  }

  function setPath(target, path, value) {
    const parts = path.split(".");
    const key = parts.pop();
    const node = parts.reduce((result, part) => result[part], target);
    node[key] = value;
  }

  function formatValue(path, value) {
    if (path.includes("Opacity")) return `${Math.round(value * 100)}%`;
    if (path === "surface.opacity" || path === "surface.shadowOpacity") return `${Math.round(value * 100)}%`;
    if (path === "surface.backgroundImageBlur") return `${value}px`;
    if (path === "layout.borderThickness") return `${value}px`;
    if (path === "motion.durationMs") return `${value}ms`;
    if (path.endsWith("Angle")) return `${value}°`;
    return String(value);
  }

  function syncControls() {
    document.querySelectorAll("[data-path]").forEach((control) => {
      const path = control.dataset.path;
      const value = getPath(theme, path);
      if (control.type === "checkbox") control.checked = value;
      else control.value = value;
      const output = document.querySelector(`[data-output-for="${path}"]`);
      if (output) output.value = formatValue(path, Number(value));
    });
    byId("preset-list").querySelectorAll(".preset-button").forEach((button) => {
      button.setAttribute("aria-pressed", String(button.dataset.presetId === theme.id));
    });
    const imageUrl = byId("theme-image-url");
    if (imageUrl) imageUrl.value = theme.surface.backgroundImage.startsWith("https://") ? theme.surface.backgroundImage : "";
    else {
      const urlControl = document.querySelector("[data-image-url]");
      if (urlControl) urlControl.value = theme.surface.backgroundImage.startsWith("https://") ? theme.surface.backgroundImage : "";
    }
  }

  function rgba(hex, alpha) {
    const value = hex.slice(1);
    const rgb = value.length === 8 ? value.slice(0, 6) : value;
    const r = parseInt(rgb.slice(0, 2), 16);
    const g = parseInt(rgb.slice(2, 4), 16);
    const b = parseInt(rgb.slice(4, 6), 16);
    const embeddedAlpha = value.length === 8 ? parseInt(value.slice(6, 8), 16) / 255 : 1;
    return `rgba(${r}, ${g}, ${b}, ${alpha * embeddedAlpha})`;
  }

  const iconSvg = {
    search: '<svg viewBox="0 0 24 24" aria-hidden="true"><circle cx="10.8" cy="10.8" r="6.8"></circle><path d="m16 16 4 4"></path></svg>',
    sparkle: '<svg viewBox="0 0 24 24" aria-hidden="true"><path d="m12 3 1.6 6.1L20 11l-6.4 1.9L12 19l-1.6-6.1L4 11l6.4-1.9L12 3Z"></path><path d="m19 15 .8 2.2L22 18l-2.2.8L19 21l-.8-2.2L16 18l2.2-.8L19 15Z"></path></svg>',
    terminal: '<svg viewBox="0 0 24 24" aria-hidden="true"><path d="m5 7 5 5-5 5m7 0h7"></path></svg>',
    bolt: '<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M13 2 4 14h7l-1 8 10-13h-7l1-7Z"></path></svg>',
    command: '<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M9 8V5a3 3 0 1 0-3 3h12a3 3 0 1 0-3-3v14a3 3 0 1 0 3-3H6a3 3 0 1 0 3 3V8Z"></path></svg>'
  };

  function buildHighlightedTitle(text) {
    const target = byId("mock-result-title");
    target.replaceChildren();
    const matchStart = theme.components.highlightMatches ? text.toLowerCase().indexOf("s") : -1;
    if (matchStart < 0) {
      target.textContent = text;
      return;
    }
    target.append(document.createTextNode(text.slice(0, matchStart)));
    const mark = document.createElement("span");
    mark.className = "mock-match";
    mark.textContent = text[matchStart];
    target.append(mark, document.createTextNode(text.slice(matchStart + 1)));
  }

  function renderPreview() {
    const preview = byId("launcher-preview");
    const search = preview.querySelector(".mock-search");
    const results = preview.querySelector(".mock-results");
    const image = theme.surface.backgroundImage;
    const style = preview.style;
    style.setProperty("--detached-gap", `${theme.layout.detachedGap}px`);
    style.setProperty("--border-size", `${theme.layout.borderThickness}px`);
    style.setProperty("--search-height", `${theme.layout.searchBarHeight}px`);
    style.setProperty("--radius", `${theme.layout.cornerRadius}px`);
    style.setProperty("--results-radius", `${theme.layout.resultsCornerRadius}px`);
    style.setProperty("--item-height", `${theme.layout.itemHeight}px`);
    style.setProperty("--surface-angle", `${theme.surface.backgroundAngle}deg`);
    style.setProperty("--border-angle", `${theme.surface.borderAngle}deg`);
    style.setProperty("--surface-start", rgba(theme.surface.backgroundStart, theme.surface.opacity));
    style.setProperty("--surface-end", rgba(theme.surface.backgroundEnd, theme.surface.opacity));
    style.setProperty("--border-start", theme.surface.borderStart);
    style.setProperty("--border-end", theme.surface.borderEnd);
    style.setProperty("--theme-image", image ? `url(${JSON.stringify(image)})` : "none");
    style.setProperty("--image-opacity", String(theme.surface.backgroundImageOpacity));
    style.setProperty("--image-blur", `${theme.surface.backgroundImageBlur}px`);
    style.setProperty("--image-fit", theme.surface.backgroundImageStretch === "uniformToFill" ? "cover" : theme.surface.backgroundImageStretch === "uniform" ? "contain" : "100% 100%");
    style.setProperty("--scrim", rgba(theme.surface.backgroundImageOverlayColor, theme.surface.backgroundImageOverlayOpacity));
    style.setProperty("--accent-color", theme.colors.accent);
    style.setProperty("--text-primary", theme.colors.primaryText);
    style.setProperty("--secondary-color", theme.colors.secondaryText);
    style.setProperty("--muted-color", theme.colors.mutedText);
    style.setProperty("--selected-bg", rgba(theme.colors.itemSelected, 0.14));
    style.setProperty("--hover-bg", rgba(theme.colors.itemHover, 0.18));
    style.setProperty("--selected-border", theme.colors.itemSelectedBorder);
    style.setProperty("--keycap-bg", theme.colors.keycapBackground);
    style.setProperty("--keycap-border", theme.colors.keycapBorder);
    style.setProperty("--keycap-text", theme.colors.keycapText);
    style.setProperty("--divider", theme.surface.dividerColor);
    style.setProperty("--footer-bg", theme.surface.footerBackground);
    style.setProperty("--shadow-color", theme.surface.shadowColor);
    style.setProperty("--shadow-blur", `${theme.surface.shadowBlur}px`);
    style.setProperty("--shadow-opacity", String(theme.surface.shadowOpacity));
    style.setProperty("--search-font", `${theme.typography.searchFontSize}px`);
    style.setProperty("--title-font", `${theme.typography.titleFontSize}px`);
    style.setProperty("--subtitle-font", `${theme.typography.subtitleFontSize}px`);
    style.setProperty("--theme-font", `"${theme.typography.fontFamily}"`);

    preview.style.width = `min(100%, ${theme.layout.width}px)`;
    preview.classList.toggle("is-unified", theme.layout.mode === "unified");
    preview.classList.toggle("is-detached", theme.layout.mode === "detached");
    preview.classList.toggle("selection-leftBar", theme.components.selectionStyle === "leftBar");
    preview.classList.toggle("selection-filledPill", theme.components.selectionStyle === "filledPill");
    preview.classList.toggle("selection-glowOutline", theme.components.selectionStyle === "glowOutline");
    preview.classList.toggle("selection-minimal", theme.components.selectionStyle === "minimal");
    preview.classList.toggle("badge-outline", theme.components.badgeStyle === "outline");
    preview.classList.toggle("badge-dot", theme.components.badgeStyle === "dot");
    preview.classList.toggle("badge-hidden", theme.components.badgeStyle === "hidden");
    preview.style.filter = `drop-shadow(0 ${Math.round(theme.surface.shadowBlur * .35)}px ${theme.surface.shadowBlur}px ${rgba(theme.surface.shadowColor, theme.surface.shadowOpacity)})`;

    const borderBackground = `linear-gradient(${theme.surface.borderAngle}deg, ${theme.surface.borderStart}, ${theme.surface.borderEnd}) border-box, linear-gradient(${theme.surface.backgroundAngle}deg, ${rgba(theme.surface.backgroundStart, theme.surface.opacity)}, ${rgba(theme.surface.backgroundEnd, theme.surface.opacity)}) padding-box`;
    [search, results].forEach((element) => {
      element.style.background = borderBackground;
      element.style.borderColor = "transparent";
      element.style.borderWidth = `${theme.layout.borderThickness}px`;
      element.style.borderStyle = "solid";
      element.style.backdropFilter = theme.surface.enableAcrylicBlur ? "blur(14px)" : "none";
    });
    search.style.borderRadius = `${theme.layout.cornerRadius}px`;
    results.style.borderRadius = `${theme.layout.resultsCornerRadius}px`;
    if (theme.layout.mode === "unified") {
      search.style.borderBottomLeftRadius = "0";
      search.style.borderBottomRightRadius = "0";
      results.style.marginTop = `${-theme.layout.borderThickness}px`;
      results.style.borderTopLeftRadius = "0";
      results.style.borderTopRightRadius = "0";
    } else {
      search.style.borderBottomLeftRadius = "";
      search.style.borderBottomRightRadius = "";
      results.style.marginTop = "0";
      results.style.borderTopLeftRadius = "";
      results.style.borderTopRightRadius = "";
    }
    byId("mock-footer").hidden = !theme.components.showFooter;
    byId("mock-placeholder").textContent = theme.typography.placeholder;
    buildHighlightedTitle("Visual Studio Code");
    byId("mock-search-icon").innerHTML = iconSvg[theme.components.searchIcon] || "";
    byId("wallpaper-caption").textContent = `${byId("wallpaper-select").selectedOptions[0].textContent} · ${theme.layout.mode} layout`;
  }

  function renderPresetList() {
    const filter = byId("preset-filter").value;
    const list = byId("preset-list");
    list.replaceChildren();
    PRESETS.filter((preset) => filter === "all" || preset.category === filter).forEach((preset) => {
      const button = document.createElement("button");
      button.type = "button";
      button.className = "preset-button";
      button.dataset.presetId = preset.id;
      button.setAttribute("aria-pressed", String(preset.id === theme.id));
      const name = document.createElement("span");
      name.textContent = preset.name;
      const category = document.createElement("span");
      category.className = "preset-category";
      category.textContent = preset.category;
      button.append(name, category);
      button.addEventListener("click", () => loadTheme(preset, "Preset loaded."));
      list.append(button);
    });
  }

  function encodeBase64Url(value) {
    const bytes = new TextEncoder().encode(value);
    let binary = "";
    for (let index = 0; index < bytes.length; index += 0x8000) {
      binary += String.fromCharCode(...bytes.subarray(index, index + 0x8000));
    }
    return btoa(binary).replace(/\+/g, "-").replace(/\//g, "_").replace(/=+$/g, "");
  }

  function decodeBase64Url(value) {
    const base64 = value.replace(/-/g, "+").replace(/_/g, "/");
    const binary = atob(base64 + "=".repeat((4 - base64.length % 4) % 4));
    const bytes = Uint8Array.from(binary, (char) => char.charCodeAt(0));
    return new TextDecoder("utf-8", { fatal: true }).decode(bytes);
  }

  function getThemeJson() {
    theme.name = theme.name.trim();
    theme.author = theme.author.trim();
    theme.id = slugify(theme.name);
    validateTheme(theme);
    return JSON.stringify(theme);
  }

  function showToast(message, actionLabel, actionHref) {
    const toast = byId("studio-toast");
    toast.replaceChildren(document.createTextNode(message));
    if (actionLabel && actionHref) {
      toast.append(document.createTextNode(" "));
      const link = document.createElement("a");
      link.textContent = actionLabel;
      link.href = actionHref;
      link.download = actionHref.startsWith("blob:") ? `${theme.id}.wstheme` : "";
      toast.append(link);
    }
    toast.hidden = false;
    window.clearTimeout(showToast.timeout);
    showToast.timeout = window.setTimeout(() => { toast.hidden = true; }, 9000);
  }

  function downloadTheme() {
    const json = getThemeJson();
    const blob = new Blob([json], { type: "application/json;charset=utf-8" });
    const url = URL.createObjectURL(blob);
    const anchor = document.createElement("a");
    anchor.href = url;
    anchor.download = `${theme.id}.wstheme`;
    document.body.append(anchor);
    anchor.click();
    anchor.remove();
    window.setTimeout(() => URL.revokeObjectURL(url), 60_000);
    return url;
  }

  async function copyShareLink() {
    const encoded = encodeBase64Url(getThemeJson());
    if (encoded.length >= URL_THEME_LIMIT) {
      showToast("This theme is too large for a share URL. Remove the embedded image, then share an HTTPS image URL.");
      return;
    }
    const url = `${location.origin}${location.pathname}#studio?t=${encoded}`;
    try {
      await navigator.clipboard.writeText(url);
      showToast("Share link copied. Anyone with the link can open this theme.");
    } catch {
      const input = document.createElement("textarea");
      input.value = url;
      input.style.position = "fixed";
      input.style.opacity = "0";
      document.body.append(input);
      input.select();
      const copied = document.execCommand("copy");
      input.remove();
      if (!copied) throw new Error("The browser could not copy the share link.");
      showToast("Share link copied. Anyone with the link can open this theme.");
    }
  }

  function getThemeDownloadUrl() {
    const blob = new Blob([getThemeJson()], { type: "application/json;charset=utf-8" });
    const url = URL.createObjectURL(blob);
    window.setTimeout(() => URL.revokeObjectURL(url), 60_000);
    return url;
  }

  function installTheme() {
    const json = getThemeJson();
    const encoded = encodeBase64Url(json);
    if (encoded.length >= URL_THEME_LIMIT) {
      const url = getThemeDownloadUrl();
      showToast("Embedded image themes are too large for an app link. Import the downloaded .wstheme in WinSpotlight Settings.", "Download .wstheme", url);
      const anchor = document.createElement("a");
      anchor.href = url;
      anchor.download = `${theme.id}.wstheme`;
      anchor.click();
      return;
    }
    const fallbackUrl = getThemeDownloadUrl();
    window.location.href = `winspotlight://theme?data=${encoded}`;
    showToast("Opening WinSpotlight… If it does not open, import the theme file in Settings.", "Download .wstheme", fallbackUrl);
  }

  function submitTheme() {
    if (theme.surface.backgroundImage.startsWith("data:image/")) {
      showToast("For gallery submissions, replace embedded artwork with an HTTPS image URL first.");
      return;
    }
    const json = getThemeJson();
    const title = `[Theme] ${theme.name}`;
    const body = [
      "## Theme submission",
      "",
      `- **Category:** ${theme.category}`,
      `- **Author:** ${theme.author}`,
      "- **Image hosting:** HTTPS URL recommended",
      "- **Review:** Pending maintainer review; this submission is not published automatically.",
      "",
      "A maintainer will review the theme JSON, image availability, and content. Only approved themes are manually added to the static gallery index.",
      "",
      "```json",
      json,
      "```"
    ].join("\n");
    const params = new URLSearchParams({ title, labels: `theme-submission,${theme.category}`, body });
    const url = `https://github.com/efdalgzbyk/WindowsSpotglight/issues/new?${params}`;
    if (url.length > 8000) {
      showToast("This theme is too large for an issue link. Replace its image with an HTTPS image URL.");
      return;
    }
    window.open(url, "_blank", "noopener,noreferrer");
  }

  function setThemeFromInput(control) {
    const path = control.dataset.path;
    let value;
    if (control.type === "checkbox") value = control.checked;
    else if (control.type === "range") value = Number(control.value);
    else value = control.value;
    setPath(theme, path, value);
    if (path === "name") theme.id = slugify(value);
    renderPreview();
    const output = document.querySelector(`[data-output-for="${path}"]`);
    if (output) output.value = formatValue(path, value);
    byId("preset-list").querySelectorAll(".preset-button").forEach((button) => button.setAttribute("aria-pressed", "false"));
  }

  function loadTheme(input, message = "Theme loaded.") {
    const candidate = clone(input);
    validateTheme(candidate);
    if (candidate.surface.backgroundImage.startsWith("https://") && !confirmRemoteImage(candidate.surface.backgroundImage)) {
      candidate.surface.backgroundImage = "";
      message += " Remote image was not loaded.";
    }
    theme = candidate;
    syncControls();
    renderPreview();
    renderPresetList();
    setStatus(message);
  }

  function setStatus(message) { byId("studio-status").textContent = message; }

  function activateTab(name, shouldScroll = false) {
    document.querySelectorAll("[data-studio-tab]").forEach((tab) => {
      const active = tab.dataset.studioTab === name;
      tab.classList.toggle("is-active", active);
      tab.setAttribute("aria-selected", String(active));
      tab.tabIndex = active ? 0 : -1;
    });
    byId("studio-editor").classList.toggle("is-active", name === "editor");
    byId("studio-editor").hidden = name !== "editor";
    byId("theme-gallery").hidden = name !== "gallery";
    if (shouldScroll) byId("theme-studio").scrollIntoView({ behavior: "smooth", block: "start" });
  }

  function setWallpaper(value) {
    const stage = byId("desktop-stage");
    stage.classList.remove("wallpaper-aurora", "wallpaper-bloom", "wallpaper-daylight", "wallpaper-cyber", "wallpaper-minimal");
    stage.classList.add(`wallpaper-${value}`);
    renderPreview();
  }

  function replayAnimation() {
    const preview = byId("launcher-preview");
    preview.classList.remove("stage-animate");
    if (theme.motion.openAnimation === "none") return;
    preview.dataset.animation = theme.motion.openAnimation;
    preview.style.setProperty("--motion-duration", `${theme.motion.durationMs}ms`);
    void preview.offsetWidth;
    preview.classList.add("stage-animate");
    preview.addEventListener("animationend", () => preview.classList.remove("stage-animate"), { once: true });
  }

  async function compressImage(file) {
    if (!["image/jpeg", "image/png", "image/webp", "image/gif"].includes(file.type)) throw new Error("Choose a JPEG, PNG, WebP, or GIF image.");
    if (file.size > 20 * 1024 * 1024) throw new Error("Choose an image smaller than 20 MB.");
    let bitmap;
    let source;
    try {
      if ("createImageBitmap" in window) {
        bitmap = await createImageBitmap(file);
        source = bitmap;
      } else {
        source = await new Promise((resolve, reject) => {
          const image = new Image();
          const url = URL.createObjectURL(file);
          image.onload = () => { URL.revokeObjectURL(url); resolve(image); };
          image.onerror = () => { URL.revokeObjectURL(url); reject(new Error("Could not read the image.")); };
          image.src = url;
        });
      }
      const scale = Math.min(1, 900 / source.width, 900 / source.height);
      const width = Math.max(1, Math.round(source.width * scale));
      const height = Math.max(1, Math.round(source.height * scale));
      const canvas = document.createElement("canvas");
      canvas.width = width;
      canvas.height = height;
      const context = canvas.getContext("2d", { alpha: false });
      if (!context) throw new Error("This browser cannot process images.");
      context.fillStyle = "#10110f";
      context.fillRect(0, 0, width, height);
      context.drawImage(source, 0, 0, width, height);
      const encode = (type) => new Promise((resolve, reject) => {
        canvas.toBlob((result) => result ? resolve(result) : reject(new Error("Could not compress the image.")), type, 0.82);
      });
      let blob = await encode("image/webp");
      if (blob.type !== "image/webp") blob = await encode("image/jpeg");
      if (blob.type !== "image/webp" && blob.type !== "image/jpeg") throw new Error("This browser cannot encode JPEG or WebP images.");
      const dataUrl = await new Promise((resolve, reject) => {
        const reader = new FileReader();
        reader.onload = () => resolve(reader.result);
        reader.onerror = () => reject(new Error("Could not encode the image."));
        reader.readAsDataURL(blob);
      });
      if (typeof dataUrl !== "string" || !isAllowedImage(dataUrl)) throw new Error("The browser returned an unsupported image format.");
      return { dataUrl, width, height, size: blob.size, type: blob.type };
    } finally {
      if (bitmap) bitmap.close();
    }
  }

  async function useImageFile(file) {
    try {
      setStatus("Compressing image in your browser…");
      const compressed = await compressImage(file);
      theme.surface.backgroundImage = compressed.dataUrl;
      syncControls();
      renderPreview();
      setStatus(`Image ready · ${compressed.width} × ${compressed.height} · ${(compressed.size / 1024).toFixed(0)} KB`);
    } catch (error) {
      setStatus(error instanceof Error ? error.message : "Could not process this image.");
    }
  }

  function importThemeFile(file) {
    if (file.size > MAX_THEME_BYTES) {
      setStatus("Theme files must be smaller than 10 MB.");
      return;
    }
    const reader = new FileReader();
    reader.onload = () => {
      try {
        const imported = JSON.parse(String(reader.result));
        loadTheme(imported, `Imported “${imported.name}”.`);
        activateTab("editor", true);
      } catch (error) {
        setStatus(error instanceof Error ? error.message : "Invalid .wstheme file.");
      }
    };
    reader.onerror = () => setStatus("Could not read the theme file.");
    reader.readAsText(file);
  }

  function renderGallery(themes, category) {
    const gallery = byId("community-gallery");
    const filtered = themes.filter((item) => category === "all" || item.category === category);
    gallery.replaceChildren();
    if (!filtered.length) {
      const empty = document.createElement("div");
      empty.className = "gallery-empty";
      empty.textContent = "No themes in this category yet. Try another filter or submit your own.";
      gallery.append(empty);
      return;
    }
    filtered.forEach((item) => {
      const card = document.createElement("article");
      card.className = "gallery-card";
      const preview = document.createElement("div");
      preview.className = "gallery-card-preview";
      const mini = document.createElement("div");
      mini.className = "gallery-mini";
      mini.style.setProperty("--mini-start", item.surface.backgroundStart);
      mini.style.setProperty("--mini-end", item.surface.backgroundEnd);
      mini.style.setProperty("--mini-accent", item.colors.accent);
      mini.style.setProperty("--mini-border", item.surface.borderStart);
      mini.style.setProperty("--mini-radius", `${Math.min(item.layout.cornerRadius, 20)}px`);
      mini.style.setProperty("--mini-text", item.colors.primaryText);
      const miniSearch = document.createElement("div");
      miniSearch.className = "gallery-mini-search";
      miniSearch.textContent = item.components.searchIcon === "terminal" ? ">_" : "⌕  " + item.typography.placeholder;
      const miniResult = document.createElement("div");
      miniResult.className = "gallery-mini-item";
      miniResult.textContent = item.name;
      mini.append(miniSearch, miniResult);
      preview.append(mini);
      const body = document.createElement("div");
      body.className = "gallery-card-body";
      const title = document.createElement("h4");
      title.textContent = item.name;
      const meta = document.createElement("div");
      meta.className = "gallery-card-meta";
      const author = document.createElement("span");
      author.textContent = item.author;
      const categoryLabel = document.createElement("span");
      categoryLabel.textContent = item.category;
      meta.append(author, categoryLabel);
      const actions = document.createElement("div");
      actions.className = "gallery-card-actions";
      const customize = document.createElement("button");
      customize.className = "studio-button";
      customize.type = "button";
      customize.textContent = "Customize";
      customize.addEventListener("click", () => {
        loadTheme(item, "Gallery theme loaded in the studio.");
        activateTab("editor", true);
      });
      const download = document.createElement("button");
      download.className = "studio-button";
      download.type = "button";
      download.textContent = "Download";
      download.addEventListener("click", () => {
        loadTheme(item, "Preparing theme download.");
        downloadTheme();
      });
      const install = document.createElement("button");
      install.className = "studio-button studio-button-primary";
      install.type = "button";
      install.textContent = "Install";
      install.addEventListener("click", () => {
        loadTheme(item, "Preparing app install.");
        installTheme();
      });
      actions.append(customize, download, install);
      body.append(title, meta, actions);
      card.append(preview, body);
      gallery.append(card);
    });
  }

  async function loadGallery() {
    let galleryThemes = PRESETS;
    try {
      const response = await fetch("./themes/index.json", { cache: "no-cache" });
      if (!response.ok) throw new Error("Gallery index is not published yet.");
      const data = await response.json();
      let items;
      if (Array.isArray(data)) {
        items = data;
      } else if (data && typeof data === "object" && data.schemaVersion === 1) {
        items = data.themes;
      }
      if (!Array.isArray(items)) throw new Error("Gallery index must contain a themes array.");
      if (items.length) {
        galleryThemes = items.map((item) => {
          const entry = item && typeof item === "object" && "theme" in item ? item.theme : item;
          return validateTheme(entry);
        });
      }
    } catch {
      galleryThemes = PRESETS;
    }
    byId("gallery-filters").replaceChildren();
    FILTER_CATEGORIES.forEach((category, index) => {
      const button = document.createElement("button");
      button.type = "button";
      button.className = `filter-button${index === 0 ? " is-active" : ""}`;
      button.textContent = category === "all" ? "All" : category[0].toUpperCase() + category.slice(1);
      button.setAttribute("aria-pressed", String(index === 0));
      button.addEventListener("click", () => {
        byId("gallery-filters").querySelectorAll(".filter-button").forEach((filter) => {
          filter.classList.toggle("is-active", filter === button);
          filter.setAttribute("aria-pressed", String(filter === button));
        });
        renderGallery(galleryThemes, category);
      });
      byId("gallery-filters").append(button);
    });
    renderGallery(galleryThemes, "all");
  }

  function readThemeFromHash() {
    if (location.hash === "#studio") {
      activateTab("editor", true);
      return;
    }
    if (location.hash === "#theme-gallery") {
      activateTab("gallery");
      window.setTimeout(() => byId("theme-gallery").scrollIntoView({ block: "start" }), 50);
      return;
    }
    if (!location.hash.startsWith("#studio?")) return;
    const encoded = new URLSearchParams(location.hash.slice("#studio?".length)).get("t");
    if (!encoded) return;
    try {
      if (encoded.length >= URL_THEME_LIMIT) throw new Error("Share link is too large.");
      const imported = JSON.parse(decodeBase64Url(encoded));
      loadTheme(imported, "Theme loaded from share link.");
      activateTab("editor");
      window.setTimeout(() => byId("theme-studio").scrollIntoView({ block: "start" }), 50);
    } catch (error) {
      setStatus(error instanceof Error ? `Invalid share link: ${error.message}` : "Invalid share link.");
    }
  }

  let theme = clone(defaultTheme);
  byId("preset-filter").addEventListener("change", renderPresetList);
  document.querySelectorAll("[data-path]").forEach((control) => {
    control.addEventListener("input", () => setThemeFromInput(control));
    control.addEventListener("change", () => setThemeFromInput(control));
  });
  document.querySelector("[data-image-url]").addEventListener("change", (event) => {
    const input = event.currentTarget;
    const value = input.value.trim();
    if (!value) {
      theme.surface.backgroundImage = "";
      renderPreview();
      setStatus("Background image removed.");
      return;
    }
    try {
      const url = new URL(value);
      if (url.protocol !== "https:" || url.username || url.password) throw new Error("Use an HTTPS image URL without embedded credentials.");
      if (!confirmRemoteImage(url.href)) {
        syncControls();
        setStatus("Remote image loading cancelled.");
        return;
      }
      theme.surface.backgroundImage = url.href;
      renderPreview();
      setStatus("HTTPS image URL applied. The image host may see your IP address.");
    } catch (error) {
      setStatus(error instanceof Error ? error.message : "Enter a valid HTTPS image URL.");
    }
  });
  byId("wallpaper-select").addEventListener("change", (event) => setWallpaper(event.currentTarget.value));
  byId("replay-animation").addEventListener("click", replayAnimation);
  byId("download-theme-button").addEventListener("click", () => {
    try { downloadTheme(); showToast("Theme downloaded as a .wstheme file."); }
    catch (error) { setStatus(error.message); }
  });
  byId("share-theme-button").addEventListener("click", () => copyShareLink().catch((error) => setStatus(error.message)));
  byId("install-theme-button").addEventListener("click", () => {
    try { installTheme(); } catch (error) { setStatus(error.message); }
  });
  byId("submit-theme-button").addEventListener("click", () => {
    try { submitTheme(); } catch (error) { setStatus(error.message); }
  });
  document.querySelectorAll("[data-studio-tab]").forEach((tab) => {
    tab.addEventListener("click", () => activateTab(tab.dataset.studioTab));
  });
  document.querySelector('a[href="#theme-gallery"]').addEventListener("click", (event) => {
    event.preventDefault();
    activateTab("gallery", true);
    history.replaceState(null, "", "#theme-gallery");
  });
  document.querySelector('a[href="#theme-studio"]').addEventListener("click", (event) => {
    event.preventDefault();
    activateTab("editor", true);
    history.replaceState(null, "", "#theme-studio");
  });
  byId("import-theme-button").addEventListener("click", () => byId("theme-file-input").click());
  byId("theme-file-input").addEventListener("change", (event) => {
    const file = event.currentTarget.files[0];
    if (file) importThemeFile(file);
    event.currentTarget.value = "";
  });
  byId("upload-image-button").addEventListener("click", () => byId("image-file-input").click());
  byId("image-drop").addEventListener("click", (event) => {
    if (event.target.id !== "upload-image-button") byId("image-file-input").click();
  });
  byId("image-file-input").addEventListener("change", (event) => {
    const file = event.currentTarget.files[0];
    if (file) useImageFile(file);
    event.currentTarget.value = "";
  });
  byId("remove-image-button").addEventListener("click", () => {
    theme.surface.backgroundImage = "";
    syncControls();
    renderPreview();
    setStatus("Background image removed.");
  });

  byId("studio-dropzone").addEventListener("dragover", (event) => {
    event.preventDefault();
    byId("studio-dropzone").classList.add("is-dragging");
  });
  byId("studio-dropzone").addEventListener("dragleave", (event) => {
    if (!byId("studio-dropzone").contains(event.relatedTarget)) byId("studio-dropzone").classList.remove("is-dragging");
  });
  byId("studio-dropzone").addEventListener("drop", (event) => {
    event.preventDefault();
    byId("studio-dropzone").classList.remove("is-dragging");
    const file = event.dataTransfer.files[0];
    if (!file) return;
    if (file.name.toLowerCase().endsWith(".wstheme") || file.type === "application/json") importThemeFile(file);
    else useImageFile(file);
  });

  document.querySelectorAll("[data-studio-tab]").forEach((tab) => { tab.tabIndex = tab.dataset.studioTab === "editor" ? 0 : -1; });
  syncControls();
  renderPresetList();
  renderPreview();
  loadGallery();
  readThemeFromHash();
})();
