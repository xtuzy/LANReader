// HTTP workaround for Blazor WebAssembly.
//
// On an insecure HTTP origin, browsers do not expose crypto.subtle.
// .NET uses crypto.subtle.digest("SHA-256", ...) for its cache key.
// This polyfill provides only that operation, using js-sha256.
//
// IMPORTANT:
// This is a local workaround for a trusted HTTP/LAN application.
// Do NOT use this as a substitute for HTTPS on a public or untrusted website.
// It is intentionally limited to SHA-256 and is NOT a replacement for
// the browser's Web Crypto API.
//
// Based on the workaround suggested by the .NET team:
// https://github.com/dotnet/runtime/blob/1c19e73c1d06e11212f4bb5772df36f58bcae5ca/src/mono/browser/test-main.mjs#L45-L55

(function () {
    // Nothing to do when the browser already provides crypto.subtle.
    if (globalThis.crypto?.subtle) {
        return;
    }

    console.info(
        "Running Blazor WebAssembly over HTTP: crypto.subtle is unavailable " +
        "in this insecure context. Using dotnet-http-polyfill.js for SHA-256."
    );

    if (!globalThis.crypto) {
        throw new Error(
            "dotnet-http-polyfill requires globalThis.crypto."
        );
    }

    if (typeof globalThis.sha256 !== "function") {
        throw new Error(
            "dotnet-http-polyfill requires js-sha256 to be loaded first."
        );
    }

    globalThis.crypto.subtle = {
        digest: async function (algorithm, data) {
            if (algorithm !== "SHA-256") {
                throw new Error(
                    "dotnet-http-polyfill only implements SHA-256."
                );
            }

            return globalThis.sha256.arrayBuffer(data);
        }
    };
})();