//! The WebView can stop waiting for an invoke without cancelling its HTTP
//! request. Keep both the permit and the shared result here, in the Hub.
use crate::domain::error::{HubError, HubResult};
use chrono::{DateTime, Utc};
use serde_json::{Value, json};
use std::collections::{HashMap, VecDeque};
use std::future::Future;
use std::sync::{Arc, Mutex, Weak};
use tokio::sync::{OnceCell, Semaphore};

const WINDOW_MS: i64 = 60_000;
const REQUEST_LIMIT: usize = 20;
const MAX_PENDING: usize = 14; // 2 running + 12 waiting
const MAX_RETRY_DELAY_MS: i64 = 5 * 60_000;

#[derive(Hash, Eq, PartialEq)]
pub(super) enum Query {
    Identity(u64),
    Cloud(u64, u64),
    Sync(u64),
    Public(String),
}

type Flight = OnceCell<HubResult<Value>>;

#[derive(Default)]
struct Budget {
    starts: VecDeque<i64>,
    blocked_until: i64,
}

fn limited(until: i64) -> HubError {
    HubError::new("PROFILE_RATE_LIMIT", "战绩查询过于频繁，请稍后再试。", "HUB")
        .with_recoverable(true)
        .with_context(json!({"status":429, "retryAt":until}))
}

fn retry_at(header: Option<&str>, now: i64) -> i64 {
    let value = header.unwrap_or_default().trim();
    let delay = value.parse::<i64>().ok().and_then(|n| n.checked_mul(1000))
        .or_else(|| DateTime::parse_from_rfc2822(value).ok().map(|t| t.timestamp_millis().saturating_sub(now)))
        .filter(|ms| *ms > 0).unwrap_or(WINDOW_MS);
    now.saturating_add(delay.clamp(15_000, MAX_RETRY_DELAY_MS))
}

// Other cloud endpoints have no profile budget, but a 429 must still
// make their background readers observe the server's Retry-After.
pub(super) fn rate_limited(header: Option<&str>) -> HubError {
    let mut err = limited(retry_at(header, Utc::now().timestamp_millis()));
    err.message = "云端请求过于频繁，请稍后再试。".into();
    err
}

impl Budget {
    fn reserve(&mut self, now: i64) -> HubResult<()> {
        self.starts.retain(|start| *start > now - WINDOW_MS && *start <= now);
        self.blocked_until = self.blocked_until.min(now.saturating_add(MAX_RETRY_DELAY_MS));
        if self.starts.len() >= REQUEST_LIMIT {
            self.blocked_until = self.blocked_until.max(self.starts[0] + WINDOW_MS);
        }
        if self.blocked_until > now {
            return Err(limited(self.blocked_until));
        }
        self.starts.push_back(now);
        Ok(())
    }
}

pub(super) struct ProfileTraffic {
    permits: Semaphore,
    flights: Mutex<HashMap<Query, Weak<Flight>>>,
    budget: Mutex<Budget>,
}

impl Default for ProfileTraffic {
    fn default() -> Self {
        Self {
            permits: Semaphore::new(2),
            flights: Mutex::default(),
            budget: Mutex::default(),
        }
    }
}

impl ProfileTraffic {
    pub(super) async fn read<F, Fut>(&self, key: Query, work: F) -> HubResult<Value>
    where
        F: FnOnce() -> Fut,
        Fut: Future<Output = HubResult<Value>>,
    {
        let flight = {
            let mut flights = self.flights.lock().unwrap();
            flights.retain(|_, flight| flight.strong_count() > 0);
            if let Some(active) = flights.get(&key).and_then(Weak::upgrade) {
                active
            } else {
                if flights.len() >= MAX_PENDING {
                    return Err(super::error("战绩查询繁忙，请稍后再试。"));
                }
                let active = Arc::new(OnceCell::new());
                flights.insert(key, Arc::downgrade(&active));
                active
            }
        };
        // Weak entries never retain a completed private response. Dropping an
        // initializer releases its permit and a remaining waiter can take over.
        flight.get_or_init(|| async move {
            let _permit = self.permits.acquire().await.map_err(|_| super::error("查询已停止。"))?;
            work().await
        }).await.clone()
    }

    pub(super) fn reserve(&self) -> HubResult<()> {
        self.budget.lock().unwrap().reserve(Utc::now().timestamp_millis())
    }

    pub(super) fn throttle(&self, header: Option<&str>) -> HubError {
        let mut budget = self.budget.lock().unwrap();
        budget.blocked_until = budget.blocked_until.max(retry_at(header, Utc::now().timestamp_millis()));
        limited(budget.blocked_until)
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use std::sync::atomic::{AtomicUsize, Ordering};

    #[test]
    fn rolling_window_and_server_backoff() {
        let mut b = Budget::default();
        for _ in 0..REQUEST_LIMIT { b.reserve(0).unwrap(); }
        assert!(b.reserve(59_999).is_err());
        b.reserve(60_000).unwrap();
        assert_eq!(retry_at(Some("73"), 0), 73_000);
        assert_eq!(retry_at(Some("Thu, 01 Jan 1970 00:01:30 GMT"), 0), 90_000);
        assert_eq!(retry_at(None, 0), 60_000);
        assert_eq!(retry_at(Some("999999999"), 0), MAX_RETRY_DELAY_MS);
        assert_eq!(retry_at(Some("Thu, 01 Jan 2099 00:00:00 GMT"), 0), MAX_RETRY_DELAY_MS);
        let traffic = ProfileTraffic::default();
        let err = traffic.throttle(Some("120"));
        assert_eq!(err.context.unwrap()["status"], 429);
        assert_eq!(traffic.reserve().unwrap_err().code, "PROFILE_RATE_LIMIT");
    }

    #[tokio::test]
    async fn concurrent_distinct_queries_hold_at_most_two_permits() {
        let traffic = ProfileTraffic::default();
        let running = AtomicUsize::new(0);
        let peak = AtomicUsize::new(0);
        let work = || async {
            let count = running.fetch_add(1, Ordering::SeqCst) + 1;
            peak.fetch_max(count, Ordering::SeqCst);
            tokio::task::yield_now().await;
            running.fetch_sub(1, Ordering::SeqCst);
            Ok(Value::Null)
        };
        let (a, b, c, d) = tokio::join!(
            traffic.read(Query::Cloud(1, 0), work),
            traffic.read(Query::Public("1".into()), work),
            traffic.read(Query::Public("2".into()), work),
            traffic.read(Query::Public("3".into()), work)
        );
        for result in [a, b, c, d] { result.unwrap(); }
        assert_eq!(peak.load(Ordering::SeqCst), 2);
        assert_eq!(running.load(Ordering::SeqCst), 0);
    }

    #[tokio::test]
    async fn concurrent_callers_share_only_the_same_session() {
        let traffic = ProfileTraffic::default();
        let calls = AtomicUsize::new(0);
        let work = || async {
            calls.fetch_add(1, Ordering::SeqCst);
            tokio::task::yield_now().await;
            Ok(json!(1))
        };
        let (a, b, c, d) = tokio::join!(
            traffic.read(Query::Cloud(1, 0), work),
            traffic.read(Query::Cloud(1, 0), work),
            traffic.read(Query::Cloud(2, 0), work),
            traffic.read(Query::Cloud(1, 1), work)
        );
        assert_eq!(a.unwrap(), b.unwrap());
        c.unwrap();
        d.unwrap();
        assert_eq!(calls.load(Ordering::SeqCst), 3);
        traffic.read(Query::Cloud(1, 0), work).await.unwrap();
        assert_eq!(calls.load(Ordering::SeqCst), 4);
    }
}
