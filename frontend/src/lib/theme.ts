export const THEME_KEY = "mawid-theme";

/** Runs before the first paint so a visitor who chose dark mode never sees a light flash. */
export const themeScript = `try{if(localStorage.getItem("${THEME_KEY}")==="dark")document.documentElement.classList.add("dark")}catch{}`;
