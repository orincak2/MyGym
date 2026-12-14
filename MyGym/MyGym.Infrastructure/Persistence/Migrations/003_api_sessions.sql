CREATE TABLE api_sessions(
  id TEXT PRIMARY KEY,
  user_id TEXT NOT NULL REFERENCES users(id) ON DELETE CASCADE,
  provider INTEGER NOT NULL CHECK(provider BETWEEN 0 AND 3),
  access_digest TEXT NOT NULL UNIQUE,
  access_expires INTEGER NOT NULL,
  refresh_digest TEXT NOT NULL UNIQUE,
  refresh_expires INTEGER NOT NULL CHECK(refresh_expires>=access_expires)
);
CREATE INDEX api_sessions_user ON api_sessions(user_id);
CREATE INDEX api_sessions_expiry ON api_sessions(refresh_expires);
