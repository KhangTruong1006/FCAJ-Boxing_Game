mergeInto(LibraryManager.library, {

    CognitoGetSessionJson: function () {

        var json = window.GameAuth? window.GameAuth.getSessionJson() : "null";
        var size = lengthBytesUTF8(json) + 1;
        var buffer = _malloc(size);

        stringToUTF8(json, buffer, size);

        return buffer;
    },

    CognitoRefreshSession: function () {

        if (window.GameAuth) {
            window.GameAuth.refresh();
        }
    },

    CognitoGetRefreshStatus: function () {

        return window.GameAuth? window.GameAuth.getRefreshStatus(): -1;
    },

    CognitoSignOut: function () {

        if (window.GameAuth) {
            window.GameAuth.logout();
        }
    }
});