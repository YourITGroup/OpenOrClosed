"""Signs in to the local test site's Management API as the unattended admin user.

Credentials come from the test site's appsettings (Development overrides the base file), so nothing
is duplicated here.

OOC_TESTSITE names the site directory under the repo root: OpenOrClosed.TestSite (the default, Umbraco 18)
or OpenOrClosed.TestSite.V19. The base URL defaults to the first https URL of that site's Umbraco.Web.UI
launch profile and can be overridden with OOC_TESTSITE_URL.
"""
import base64, hashlib, http.cookiejar, json, os, re, ssl, sys, urllib.error, urllib.parse, urllib.request
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent.parent
SITE = ROOT / (os.environ.get("OOC_TESTSITE") or "OpenOrClosed.TestSite")


def _default_base():
    settings = json.loads((SITE / "Properties" / "launchSettings.json").read_text(encoding="utf-8-sig"))
    urls = settings["profiles"]["Umbraco.Web.UI"]["applicationUrl"].split(";")
    return next(u for u in urls if u.startswith("https://"))


BASE = (os.environ.get("OOC_TESTSITE_URL") or _default_base()).rstrip("/")

# Local dev site with a self-signed certificate.
_ctx = ssl.create_default_context()
_ctx.check_hostname = False
_ctx.verify_mode = ssl.CERT_NONE
_jar = http.cookiejar.CookieJar()


class _NoRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, *args, **kwargs):
        return None


_opener = urllib.request.build_opener(
    urllib.request.HTTPSHandler(context=_ctx), urllib.request.HTTPCookieProcessor(_jar), _NoRedirect())


def req(method, path, body=None, headers=None, form=False):
    """Sends a request and returns (status, headers, body text); HTTP errors are returned, not raised."""
    h = dict(headers or {})
    data = None
    if body is not None:
        if form:
            data = urllib.parse.urlencode(body).encode()
            h["Content-Type"] = "application/x-www-form-urlencoded"
        else:
            data = json.dumps(body).encode()
            h["Content-Type"] = "application/json"
    request = urllib.request.Request(BASE + path, data=data, headers=h, method=method)
    try:
        response = _opener.open(request)
        return response.status, dict(response.headers), response.read().decode()
    except urllib.error.HTTPError as e:
        return e.code, dict(e.headers), e.read().decode()


def _credentials():
    unattended = {}
    for name in ("appsettings.json", "appsettings.Development.json"):
        path = SITE / name
        if path.exists():
            settings = json.loads(path.read_text(encoding="utf-8-sig"))
            unattended.update(settings.get("Umbraco", {}).get("CMS", {}).get("Unattended", {}))
    email, password = unattended.get("UnattendedUserEmail"), unattended.get("UnattendedUserPassword")
    if not email or not password:
        sys.exit("No Unattended user credentials found in the test site's appsettings.")
    return email, password


def token():
    """Signs in and returns the access token (Umbraco 18 and earlier), or None when the cookie session is enough (19)."""
    email, password = _credentials()
    s, _, b = req("POST", "/umbraco/management/api/v1/security/back-office/login", {"username": email, "password": password})
    if s != 200:
        sys.exit(f"login failed ({s}): {b}")

    verifier = base64.urlsafe_b64encode(os.urandom(32)).rstrip(b"=").decode()
    challenge = base64.urlsafe_b64encode(hashlib.sha256(verifier.encode()).digest()).rstrip(b"=").decode()
    redirect = BASE + "/umbraco/oauth_complete"
    query = urllib.parse.urlencode({
        "client_id": "umbraco-back-office", "redirect_uri": redirect, "response_type": "code",
        "scope": "offline_access", "code_challenge": challenge, "code_challenge_method": "S256", "state": "seed"})
    s, h, b = req("GET", "/umbraco/management/api/v1/security/back-office/authorize?" + query)
    match = re.search(r"code=([^&]+)", h.get("Location") or h.get("location") or "")
    if not match and s == 400 and "redirect_uri" in b:
        # Umbraco 19 dropped the PKCE flow for the back office: the login above already set the auth cookie,
        # which the cookie jar sends on every later request, so there is no bearer token.
        return None
    if not match:
        sys.exit(f"authorize failed ({s}): {b[:300]}")

    s, _, b = req("POST", "/umbraco/management/api/v1/security/back-office/token", {
        "grant_type": "authorization_code", "code": urllib.parse.unquote(match.group(1)), "redirect_uri": redirect,
        "client_id": "umbraco-back-office", "code_verifier": verifier}, form=True)
    if s != 200:
        sys.exit(f"token failed ({s}): {b[:300]}")
    return json.loads(b).get("access_token")
