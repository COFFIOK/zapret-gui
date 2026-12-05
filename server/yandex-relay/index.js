// Zapret — запасной вход на сервер Zapret через Yandex Cloud Functions · by COFFIOK
// У части российских провайдеров Cloudflare режут (обрыв после ~16 КБ), а Яндекс внутри России — нет.
// Функция просто пересылает запрос приложения на основной сервер и возвращает ответ как есть.
// Вызов: https://functions.yandexcloud.net/<id функции>?p=/mines/top?level=all
// Переменная окружения RELAY_KEY — тот же секрет, что у воркера в Cloudflare (по нему воркер верит настоящему адресу пользователя).
'use strict';
const ORIGIN = 'https://zapret-share.chodaniel07.workers.dev';
// только адреса приложения (без страницы статистики и команд автора)
const ALLOWED = /^\/(s|s\/[A-Za-z0-9-]{4,12}|t\/[a-z]+|mines\/(score|top|badges)|chat\/(send|get|img)|chat\/img\/[a-z0-9]{20})$/;

function out(status, obj) {
  return { statusCode: status, headers: { 'content-type': 'application/json; charset=utf-8' }, body: JSON.stringify(obj), isBase64Encoded: false };
}

module.exports.handler = async function (event) {
  const q = event.queryStringParameters || {};
  const p = typeof q.p === 'string' ? q.p : '';
  let u;
  try { u = new URL(p, ORIGIN); } catch (e) { return out(400, { error: 'bad path' }); }
  if (u.origin !== ORIGIN || !ALLOWED.test(u.pathname)) return out(404, { error: 'not found' });
  const method = (event.httpMethod || 'GET').toUpperCase();
  if (method !== 'GET' && method !== 'POST') return out(405, { error: 'method' });
  const h = {};
  for (const k of Object.keys(event.headers || {})) h[k.toLowerCase()] = event.headers[k];
  const headers = {
    'user-agent': h['user-agent'] || 'ZapretGUI',
    'x-relay-key': process.env.RELAY_KEY || '',
    'x-relay-ip': (event.requestContext && event.requestContext.identity && event.requestContext.identity.sourceIp) || '',
  };
  if (h['content-type']) headers['content-type'] = h['content-type'];
  let body;
  if (method === 'POST' && event.body) body = event.isBase64Encoded ? Buffer.from(event.body, 'base64') : event.body;
  let r;
  try { r = await fetch(u.toString(), { method, headers, body, signal: AbortSignal.timeout(25000) }); }
  catch (e) { return out(502, { error: 'origin unreachable' }); }
  const type = r.headers.get('content-type') || 'application/octet-stream';
  const buf = Buffer.from(await r.arrayBuffer());
  const text = /json|text/.test(type);
  return { statusCode: r.status, headers: { 'content-type': type, 'cache-control': 'no-store' }, body: text ? buf.toString('utf8') : buf.toString('base64'), isBase64Encoded: !text };
};
