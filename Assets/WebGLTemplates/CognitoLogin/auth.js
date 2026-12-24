const GameAuth = (() => {

    // ===== AWS Configuration =====

    const config = {
        domain: "https://ap-southeast-1wgrlqslpq.auth.ap-southeast-1.amazoncognito.com",
        clientId: "jfv9mhpatlq22t7irt7j78su6",
        redirectUri: "https://d2t9n26dud37kh.cloudfront.net/index.html",

        scope: "openid phone email"
    };

    const transactionKey = "boxing.oauth.transaction";

    let session = null;
    let unity = null;
    let refreshTimer = null;
    let refreshJob = null;
    let signingOut = false;

    // ===== PKCE Helpers =====

    function base64Url(bytes) {
        return btoa(String.fromCharCode(...bytes))
            .replace(/\+/g, "-")
            .replace(/\//g, "_")
            .replace(/=+$/, "");
    }

    function randomString() {
        const bytes = crypto.getRandomValues(new Uint8Array(32));

        return base64Url(bytes);
    }

    async function createChallenge(verifier) {
        const data = new TextEncoder().encode(verifier);

        const hash = await crypto.subtle.digest( "SHA-256", data);

        return base64Url(new Uint8Array(hash));
    }

    // ===== Redirect to Cognito =====

    async function login() {
        const verifier = randomString();
        const state = randomString();

        const challenge = await createChallenge(verifier);

        sessionStorage.setItem(
            transactionKey,
            JSON.stringify({
                verifier,
                state,
                createdAt: Date.now()
            })
        );

        const params = new URLSearchParams({
            response_type: "code",
            client_id: config.clientId,
            redirect_uri: config.redirectUri,
            scope: config.scope,
            state: state,
            code_challenge: challenge,
            code_challenge_method: "S256"
        });

        window.location.assign(
            config.domain + "/oauth2/authorize?" + params
        );
    }

    // ===== Token Endpoint =====

    async function requestTokens(parameters) {
        const response = await fetch(
            config.domain + "/oauth2/token",
            {
                method: "POST",
                headers: {
                    "Content-Type":
                        "application/x-www-form-urlencoded"
                },
                body: new URLSearchParams(parameters),
                cache: "no-store",
                credentials: "omit",
                signal: AbortSignal.timeout(15000)
            }
        );

        if (!response.ok) {
            throw new Error("Cognito token request failed.");
        }

        return await response.json();
    }

    // Decode claims for local display only.
    // API Gateway performs actual JWT verification.

    function decodeClaims(token) {
        const part = token.split(".")[1]
            .replace(/-/g, "+")
            .replace(/_/g, "/");

        const padded = part.padEnd(
            Math.ceil(part.length / 4) * 4, "="
        );

        const bytes = Uint8Array.from(
            atob(padded),
            char => char.charCodeAt(0)
        );

        return JSON.parse(
            new TextDecoder().decode(bytes)
        );
    }

    // ===== Save Authentication Session =====

    function saveSession(tokens) {
        const claims = decodeClaims(tokens.access_token);

        if (claims.token_use !== "access" || claims.client_id !== config.clientId || !claims.sub || !Number.isFinite(claims.exp) || claims.exp * 1000 <= Date.now()) {
            throw new Error("Invalid access token.");
        }

        session = {
            accessToken: tokens.access_token,

            refreshToken: tokens.refresh_token || session?.refreshToken,

            username: claims.username || claims.sub,

            expiresAt: claims.exp * 1000
        };

        if (!signingOut) {
            sendSessionToUnity();
            scheduleRefresh();
        }
    }

    // ===== Handle Cognito Callback =====

    async function handleCallback(params) {
        const saved = JSON.parse(sessionStorage.getItem(transactionKey) || "null");

        sessionStorage.removeItem(transactionKey);

        // Remove the authorization code from the URL.
        history.replaceState(null, "", config.redirectUri);

        if (!saved || params.get("state") !== saved.state || Date.now() - saved.createdAt > 600000) {
            throw new Error("Invalid login transaction.");
        }

        if (params.has("error") || !params.has("code")) {
            throw new Error("Cognito sign-in failed.");
        }

        const tokens = await requestTokens({
            grant_type: "authorization_code",
            client_id: config.clientId,
            redirect_uri: config.redirectUri,
            code: params.get("code"),
            code_verifier: saved.verifier
        });

        saveSession(tokens);
    }

    // ===== Communication With Unity =====

    function attachUnity(instance) {
        unity = instance;
        sendSessionToUnity();
    }

    function sendSessionToUnity() {
        if (!unity || !session || signingOut) {
            return;
        }

        const payload = {
            accessToken: session.accessToken,
            username: session.username,
            expiresIn: Math.floor(
                (session.expiresAt - Date.now()) / 1000
            )
        };

        if (payload.expiresIn <= 0) {
            return;
        }

        unity.SendMessage(
            "NetworkManager",
            "ReceiveBrowserSession",
            JSON.stringify(payload)
        );
    }

    // ===== Token Refresh =====

    function scheduleRefresh() {
        clearTimeout(refreshTimer);

        const delay = Math.max(
            1000,
            session.expiresAt - Date.now() - 60000
        );

        refreshTimer = setTimeout(
            refreshSession,
            delay
        );
    }

    function refreshSession() {
        if (!session || signingOut || refreshJob) {
            return refreshJob;
        }

        refreshJob = (async () => {
            try {
                if (!session.refreshToken) {
                    throw new Error("No refresh token.");
                }

                const tokens = await requestTokens({
                    grant_type: "refresh_token",
                    client_id: config.clientId,
                    refresh_token: session.refreshToken
                });

                saveSession(tokens);
            }
            catch {
                if (!signingOut) {
                    if (Date.now() < session.expiresAt) {
                        clearTimeout(refreshTimer);

                        refreshTimer = setTimeout(
                            refreshSession, 5000
                        );
                    } else {
                        session = null;

                        window.location.replace(
                            config.redirectUri
                        );
                    }
                }
            }
            finally {
                refreshJob = null;
            }
        })();

        return refreshJob;
    }

    // Handle timer throttling in background browser tabs.

    window.addEventListener("focus", () => {
        if (
            session &&
            session.expiresAt - Date.now() < 60000
        ) {
            refreshSession();
        }
    });

    // ===== Logout =====

    async function logout() {
        if (signingOut) return;

        signingOut = true;

        clearTimeout(refreshTimer);

        if (refreshJob) {
            await refreshJob;
        }

        const refreshToken = session?.refreshToken;

        session = null;

        sessionStorage.removeItem(transactionKey);

        // Attempt to revoke this login's refresh token.

        if (refreshToken) {
            try {
                const response = await fetch(
                    config.domain + "/oauth2/revoke",
                    {
                        method: "POST",
                        headers: {
                            "Content-Type":
                                "application/x-www-form-urlencoded"
                        },
                        body: new URLSearchParams({
                            token: refreshToken,
                            client_id: config.clientId
                        }),
                        signal: AbortSignal.timeout(5000)
                    }
                );

                if (!response.ok) {
                    console.warn("Token revocation failed.");
                }
            }
            catch {
                console.warn("Token revocation unavailable.");
            }
        }

        const params = new URLSearchParams({
            client_id: config.clientId,
            logout_uri: config.redirectUri
        });

        window.location.replace(
            config.domain + "/logout?" + params
        );
    }

    // ===== Initialize Application =====

    async function start(startUnity) {
        const params = new URLSearchParams(
            window.location.search
        );

        const gate = document.getElementById("auth-gate");
        const status = document.getElementById("auth-status");
        const button = document.getElementById("sign-in-button");

        button.onclick = () => {
            button.disabled = true;

            login().catch(() => {
                status.textContent = "Cannot start sign-in.";
                button.disabled = false;
            });
        };

        if (!params.has("code") && !params.has("error")) {

            button.hidden = true;
            status.textContent = "Redirecting to Cognito...";

            try {
                await login();
            }
            catch {
                status.textContent = "Cannot start sign-in.";
                button.hidden = false;
                button.disabled = false;
            }

            return;
        }

        button.disabled = true;

        try {
            status.textContent = "Signing in...";

            await handleCallback(params);

            gate.hidden = true;

            document.getElementById(
                "unity-container"
            ).style.display = "";

            startUnity();
        }
        catch {
            status.textContent =
                "Authentication failed. Please sign in again.";

            button.disabled = false;
        }
    }

    return {
        start,
        attachUnity,
        logout
    };

})();

window.GameAuth = GameAuth;