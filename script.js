// Prévient les visiteurs qui ne sont pas sous Windows
if (!/Windows/i.test(navigator.userAgent)) {
  document.getElementById('osWarn').hidden = false;
}
