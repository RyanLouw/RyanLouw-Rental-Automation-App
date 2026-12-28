-- Additive V2 demo schema. Production migration must be reviewed separately.
CREATE TABLE IF NOT EXISTS v2_billing_settings (
    id integer PRIMARY KEY CHECK (id = 1),
    due_day integer NOT NULL CHECK (due_day BETWEEN 1 AND 28),
    annual_interest_rate numeric(10,6) NOT NULL CHECK (annual_interest_rate >= 0),
    late_payment_fee numeric(12,2) NOT NULL CHECK (late_payment_fee >= 0)
);
INSERT INTO v2_billing_settings(id, due_day, annual_interest_rate, late_payment_fee)
VALUES (1, 4, 0.23, 200.00) ON CONFLICT (id) DO NOTHING;
