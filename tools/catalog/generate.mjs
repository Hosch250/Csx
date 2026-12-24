// Regenerates src/Csx.Html/Generated and src/Csx.Browser/Generated: npm ci && npm run generate
import { generateBrowser } from "./browser.mjs";
import { Output } from "./csharp.mjs";
import { generateHtml } from "./html.mjs";
import { generateStyle } from "./style.mjs";
import { cssTypings, domTypings, reactDomTables, reactTypings } from "./typings.mjs";

const tables = reactDomTables();
const html = new Output("../../src/Csx.Html/Generated");
generateHtml(reactTypings(), tables, html);
generateStyle(cssTypings(), tables, html);
generateBrowser(domTypings(), new Output("../../src/Csx.Browser/Generated"));
