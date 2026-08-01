---
name: qz-receipt-printing
description: Silent 80mm thermal receipt printing via QZ Tray — ESC/POS receipts printed from the POS without a per-print permission prompt. Covers the RSA request-signing endpoints (QzController), the qz-print.js wrapper, the certificate/key storage, ESC/POS helpers, printer targeting, and the window.print() fallback. Use when working on receipt printing, QZ Tray, thermal printers, ESC/POS, or the print flow at the till.
---

# QZ Tray Receipt Printing

Silent 80mm thermal receipts from the POS. QZ Tray (desktop app) prints raw ESC/POS; the site signs each request so QZ stops prompting.

## Files
- Controller `Dashboard/QzController.php` (signing endpoints)
- JS `public/js/qz-print.js` (wrapper), `public/vendor/qz/qz-tray.js` (vendor lib, load first)
- Keys `storage/app/qz/private-key.pem`, `storage/app/qz/digital-certificate.txt` (generated with openssl; **never exposed** except the public cert)
- Used by `public/js/pos.js` at checkout

## Why signing
QZ Tray shows a security prompt on every **unsigned** print request and refuses to persist "Remember" for unsigned sites (greyed Allow). Signing each request with our RSA key + serving the matching certificate makes QZ trust the site silently.

## Endpoints (auth; QzController)
- `GET /admin/qz/certificate` → the public certificate (text/plain, safe to expose). 404 if missing.
- `GET /admin/qz/sign?request=<string>` → base64 SHA-512 signature of the request string, signed with the private key. 500 if key missing/invalid.

The private key never leaves the server; the browser only fetches the public cert and asks the backend to sign each challenge.

## Browser wrapper (qz-print.js)
- Wires QZ to native Promises; sets `setCertificatePromise` (fetch `/admin/qz/certificate`), `setSignatureAlgorithm('SHA512')`, `setSignaturePromise` (fetch `/admin/qz/sign?request=…`).
- `WIDTH = 48` chars (80mm, Font A). Helpers: `QZP.lr(left,right)` (padded line), `QZP.line(ch)`, `QZP.center(t)`, and `E` = ESC/POS codes (init, align, bold, big/normal, cut, feed).
- Connection: `QZP.available()`, `QZP.connect()` (reuses active websocket). `QZP.printRaw()` sends the receipt.
- **Printer target**: `localStorage 'qzPrinter'` name, else the OS default printer (set the SpeedX SP-200U default on a dedicated POS PC).

## Fallback
If QZ Tray isn't running, `QZP.printRaw()` rejects and the caller falls back to `window.print()`.

## Extending
Change receipt layout in the ESC/POS builder (pos.js using `QZP` helpers). Rotate keys with openssl in `storage/app/qz/`. Related: `pos-terminal`.
