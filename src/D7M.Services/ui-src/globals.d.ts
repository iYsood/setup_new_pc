// What the two hosts put on window: WebView2 (Windows) and Photino (Linux), and the mock backend used outside the app.
interface Window {
  chrome?: { webview?: { postMessage(msg: unknown): void; addEventListener(type: 'message', fn: (e: { data: any }) => void): void } };
  Mock?: { call(cmd: string, args: object): Promise<any> };
}
interface External { sendMessage?(msg: string): void; receiveMessage?(fn: (msg: string) => void): void }

// Built by build.mjs from locales/*.json.
declare module 'd7m:locales' { export const LOCALES: Record<string, Record<string, any>> }
