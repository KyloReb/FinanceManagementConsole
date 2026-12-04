// k6 smoke + short ramp test for the FMC API.
// Run: k6 run load/k6-smoke.js --summary-export=load/k6-summary.json
// Required env: BASE_URL (API base URL, e.g. https://api.example.com).
// Optional env: K6_AUTH_TOKEN — Bearer token for the [Authorize] endpoint.

import http from 'k6/http';
import { check, sleep } from 'k6';

const BASE_URL = (__ENV.BASE_URL || 'http://localhost:5000').replace(/\/+$/, '');
const TOKEN = __ENV.K6_AUTH_TOKEN || '';

const headers = { Accept: 'application/json' };
// Attach the Bearer header only when a token was supplied.
if (TOKEN) {
  headers.Authorization = `Bearer ${TOKEN}`;
}

export const options = {
  executor: 'ramping-vus',
  startVUs: 1,
  stages: [
    { duration: '5s', target: 1 },   // smoke: single VU
    { duration: '10s', target: 5 },  // short ramp up
    { duration: '10s', target: 10 }, // brief sustained load
    { duration: '5s', target: 0 },   // ramp down
  ],
  thresholds: {
    'http_req_duration': ['p(95)<300'], // API p95 budget: < 300 ms
    'checks': ['rate>0.99'],            // > 99% of checks must pass
  },
};

export default function () {
  const live = http.get(`${BASE_URL}/health/live`, { headers });
  check(live, {
    'live returns 200': (r) => r.status === 200,
  });

  const ready = http.get(`${BASE_URL}/health/ready`, { headers });
  check(ready, {
    'ready returns 200': (r) => r.status === 200,
  });

  // Representative authenticated API GET (controller is [Authorize]).
  const recent = http.get(`${BASE_URL}/api/transactions/recent?count=50`, { headers });
  check(recent, {
    'recent transactions returns 200': (r) => r.status === 200,
    'recent transactions returns a JSON array': (r) => {
      try {
        return Array.isArray(JSON.parse(r.body));
      } catch (e) {
        return false;
      }
    },
  });

  sleep(1);
}
