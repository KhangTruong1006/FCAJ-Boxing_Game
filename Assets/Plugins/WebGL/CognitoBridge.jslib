mergeInto(LibraryManager.library, {
    CognitoLogout: function () {
        window.GameAuth.logout();
    }
});