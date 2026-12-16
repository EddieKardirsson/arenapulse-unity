mergeInto(LibraryManager.library, {
  NotifyUnityReady: function () {
    window.dispatchEvent(new CustomEvent("arenapulse:unity-ready"));
  },

  NotifyRunCompleted: function (jsonPtr) {
    var jsonString = UTF8ToString(jsonPtr);
    window.dispatchEvent(
      new CustomEvent("arenapulse:run-completed", { detail: jsonString })
    );
  },

  NotifyRunRestarted: function () {
    window.dispatchEvent(new CustomEvent("arenapulse:run-restarted"));
  }
});