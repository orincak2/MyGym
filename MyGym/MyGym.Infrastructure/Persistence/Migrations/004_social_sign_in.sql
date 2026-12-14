CREATE TABLE social_sign_in_attempts(
  digest TEXT NOT NULL PRIMARY KEY,
  provider INTEGER NOT NULL CHECK(provider BETWEEN 1 AND 3),
  challenge TEXT NOT NULL,
  link_user TEXT REFERENCES users(id) ON DELETE CASCADE,
  provider_verifier TEXT,
  nonce TEXT,
  expires INTEGER NOT NULL
);
CREATE INDEX social_sign_in_attempts_expiry ON social_sign_in_attempts(expires);

CREATE TABLE social_sign_in_tickets(
  digest TEXT NOT NULL PRIMARY KEY,
  provider INTEGER NOT NULL CHECK(provider BETWEEN 1 AND 3),
  challenge TEXT NOT NULL,
  link_user TEXT REFERENCES users(id) ON DELETE CASCADE,
  subject TEXT NOT NULL,
  email TEXT,
  display_name TEXT,
  expires INTEGER NOT NULL
);
CREATE INDEX social_sign_in_tickets_expiry ON social_sign_in_tickets(expires);
