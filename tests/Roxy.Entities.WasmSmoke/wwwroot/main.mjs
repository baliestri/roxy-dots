import { dotnet } from './_framework/dotnet.js';

const { runMain, exit } = await dotnet.create();
const code = await runMain();
exit(code);
