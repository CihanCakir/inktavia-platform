"""Audit one mobile service-account audience, using a pre-authenticated kcadm.
Default is read-only (exit 2 when missing). Review the selected server and
realm before --apply. No role grants, new clients or session invalidation.
"""
import argparse
import json
import re
import subprocess

CLIENT = "marine-mobile-bff"
TARGET = "marine-intelligence-api"
MAPPER = {
    "name": "audience-" + TARGET,
    "protocol": "openid-connect",
    "protocolMapper": "oidc-audience-mapper",
    "config": {"included.client.audience": TARGET,
               "id.token.claim": "false", "access.token.claim": "true"},
}


def reconcile(api, apply=False):
    clients = api("get", "clients")
    if len(clients) != 1:
        raise ValueError("Expected one mobile client")
    c = clients[0]
    if (c.get("clientId") != CLIENT or c.get("protocol") != "openid-connect"
            or c.get("enabled") is not True or c.get("serviceAccountsEnabled") is not True
            or c.get("publicClient") is not False or not re.fullmatch(r"[a-zA-Z0-9_-]+", c.get("id", ""))):
        raise ValueError("Unexpected mobile service account")
    path = f"clients/{c['id']}/protocol-mappers/models"

    def present():
        found = []
        for m in api("get", path):
            cfg = m.get("config") or {}
            if (m.get("name") == MAPPER["name"] or TARGET in
                    (cfg.get("included.client.audience"), cfg.get("included.custom.audience"))):
                found.append(m)
        if not found:
            return False
        if len(found) == 1:
            m = found[0]
            cfg = m.get("config") or {}
            if (m.get("protocol") == MAPPER["protocol"] and m.get("protocolMapper") == MAPPER["protocolMapper"]
                    and cfg.get("access.token.claim") == "true" and cfg.get("id.token.claim") == "false"
                    and TARGET in (cfg.get("included.client.audience"), cfg.get("included.custom.audience"))):
                return True
        raise ValueError("Conflicting audience mapping; inspect manually")

    if present():
        return "present"
    if not apply:
        return "missing"
    api("create", path, MAPPER)
    if not present():
        raise ValueError("Mapper was not persisted")
    return "added"


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--realm", required=True)
    parser.add_argument("--apply", action="store_true")
    parser.add_argument("kcadm", nargs="+", help="kcadm.sh or a wrapper with a preselected server")
    args = parser.parse_args()
    if not re.fullmatch(r"[a-zA-Z0-9_][a-zA-Z0-9_.-]*", args.realm):
        parser.error("Invalid realm")

    def api(verb, path, body=None):
        cmd = args.kcadm + [verb, path, "-r", args.realm]
        if path == "clients":
            cmd += ["-q", "clientId=" + CLIENT, "--fields",
                    "id,clientId,protocol,enabled,serviceAccountsEnabled,publicClient"]
        if body is not None:
            cmd += ["-f", "-"]
        proc = subprocess.run(cmd, input=json.dumps(body) if body is not None else "",
                              capture_output=True, text=True, timeout=45, check=True)
        return json.loads(proc.stdout) if verb == "get" else None

    status = reconcile(api, apply=args.apply)
    print(status)
    return 2 if status == "missing" else 0


if __name__ == "__main__":
    raise SystemExit(main())
