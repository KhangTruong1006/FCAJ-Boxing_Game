import {Amplify} from "aws-amplify";
import {signInWithRedirect, signOut, fetchAuthSession} from "aws-amplify/auth";
import "aws-amplify/auth/enable-oauth-listener";
import {cognitoUserPoolsTokenProvider} from "aws-amplify/auth/cognito";
import {sessionStorage} from "aws-amplify/utils";

// AWS Configuration
const GAME_URL = "https://d2t9n26dud37kh.cloudfront.net/";
const SIGN_OUT_URL = GAME_URL + "signed-out.html";

const callbackParams = new URLSearchParams(window.location.search);

const returningFromCognito = callbackParams.has("code") || callbackParams.has("error");

Amplify.configure({
    Auth: {
        Cognito: {
            userPoolId: "ap-southeast-1_WGRLQsLPq",
            userPoolClientId: "jfv9mhpatlq22t7irt7j78su6",

            loginWith: {
                oauth: {
                    domain: "ap-southeast-1wgrlqslpq.auth.ap-southeast-1.amazoncognito.com",

                    scopes: [
                        "openid",
                        "profile",
                        "email"
                    ],

                    redirectSignIn: [GAME_URL],
                    redirectSignOut: [SIGN_OUT_URL],
                    responseType: "code"
                }
            }
        }
    }
});

cognitoUserPoolsTokenProvider().setKeyValueStorage(sessionStorage);

// Session management
let currentSession = null;
let refreshStatus = -1;

async function readSession(forceRefresh = false) {

    const session = await fetchAuthSession({
        forceRefresh: forceRefresh
    });

    const token = session.tokens?.idToken;

    if (!token) {
        return null;
    }

    const payload = token.payload;

    if (!payload.sub || !payload.exp || payload.exp <= Date.now() / 1000) {

        return null;
    }

    return {
        idToken: token.toString(),

        username:
            payload["cognito:username"] ??
            payload.sub,

        sub: payload.sub,

        expiresAt: Number(payload.exp)
    };
}

// Initial Authentication
async function initialize() {
    if (callbackParams.has("error")) {
        throw new Error("Cognito authentication failed.");
    }

    currentSession = await readSession();

    if (currentSession) {

        refreshStatus = 1;

        if (returningFromCognito) {
            window.history.replaceState(
                null,
                "",
                GAME_URL
            );
        }

        return true;
    }

    if (returningFromCognito) {
        throw new Error(
            "Could not initialize the authentication session."
        );
    }

    await signInWithRedirect();

    return false;
}

// Token refresh 
async function refresh() {
    if (refreshStatus === 0) {
        return;
    }

    refreshStatus = 0;

    try {
        const updatedSession = await readSession(true);

        if (!updatedSession || !currentSession || updatedSession.sub !== currentSession.sub) {

            throw new Error("Invalid refreshed session.");
        }

        currentSession = updatedSession;
        refreshStatus = 1;

    } catch {
        currentSession = null;
        refreshStatus = -1;
    }
}

// Logout
async function logout() {

    currentSession = null;
    refreshStatus = -1;

    try {
        await signOut({
            global: false,
            oauth: {
                redirectUrl: SIGN_OUT_URL
            }
        });

    } catch {

        alert(
            "Could not complete sign-out. " +
            "Reload and try again or close this tab."
        );
    }
}

// Expose functions to Unity
window.GameAuth = {
    initialize: initialize,
    refresh: refresh,
    logout: logout,

    getRefreshStatus: function () {
        return refreshStatus;
    },

    getSessionJson: function () {
        return JSON.stringify(currentSession);
    }
};