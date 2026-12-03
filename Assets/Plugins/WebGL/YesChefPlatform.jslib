mergeInto(LibraryManager.library, {
  YesChefTouchHardware: function () {
    return (navigator.maxTouchPoints > 0 &&
      (window.matchMedia('(pointer: coarse)').matches || /Android|iPhone|iPad/i.test(navigator.userAgent))) ? 1 : 0;
  }
});
