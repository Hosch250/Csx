import { dotnet } from "./_framework/dotnet.js";
import { connect } from "./_content/Csx.Dom/host.js";

const runtime = await dotnet.create();
await connect(runtime);
await runtime.runMain();
