-- Only called by the explicitly guarded local demo bootstrap.
-- Synthetic records; never read or clone production data.
DO $$
DECLARE
    m date := date_trunc('month', current_date)::date;
    prev date := (m - interval '1 month')::date;
    prop integer; tenant_id_var integer; lease_id_var integer;
    rate_id integer; payment_id bigint; service_id bigint; service_type_var integer;
BEGIN
    INSERT INTO property(name, address_line1) VALUES ('Demo Aloe', 'Demo property 1') RETURNING id INTO prop;
    INSERT INTO tenant(full_name, email, payment_reference) VALUES ('Demo Tenant A', 'tenant-a@example.invalid', 'DEMO-ALOE') RETURNING id INTO tenant_id_var;
    INSERT INTO lease(property_id, tenant_id, start_date) VALUES(prop, tenant_id_var, prev) RETURNING id INTO lease_id_var;

    INSERT INTO rent_rate(lease_id, effective_from, amount) VALUES(lease_id_var, prev, 10000) RETURNING id INTO rate_id;
    INSERT INTO statement_sdt(property_id, tenant_id, lease_id, entry_date, entry_type, description, amount, source_table, source_id)
    VALUES(prop, tenant_id_var, lease_id_var, prev, 'Rent', 'Rent', 10000, 'rent_rate', rate_id);
    INSERT INTO payment(lease_id, paid_on, amount, reference) VALUES(lease_id_var, prev + 2, 10000, 'DEMO-ALOE') RETURNING id INTO payment_id;
    INSERT INTO statement_sdt(property_id, tenant_id, lease_id, entry_date, entry_type, description, amount, source_table, source_id)
    VALUES(prop, tenant_id_var, lease_id_var, prev + 2, 'Payment', 'Payment received', -10000, 'payment', payment_id);
    INSERT INTO rent_rate(lease_id, effective_from, amount) VALUES(lease_id_var, m, 10000) RETURNING id INTO rate_id;
    INSERT INTO statement_sdt(property_id, tenant_id, lease_id, entry_date, entry_type, description, amount, source_table, source_id)
    VALUES(prop, tenant_id_var, lease_id_var, m, 'Rent', 'Rent', 10000, 'rent_rate', rate_id);
    INSERT INTO payment(lease_id, paid_on, amount, reference) VALUES(lease_id_var, m + 2, 6000, 'DEMO-ALOE') RETURNING id INTO payment_id;
    INSERT INTO statement_sdt(property_id, tenant_id, lease_id, entry_date, entry_type, description, amount, source_table, source_id)
    VALUES(prop, tenant_id_var, lease_id_var, m + 2, 'Payment', 'Payment received', -6000, 'payment', payment_id);
    INSERT INTO payment(lease_id, paid_on, amount, reference) VALUES(lease_id_var, m + 4, 2000, 'DEMO SMITH') RETURNING id INTO payment_id;
    INSERT INTO statement_sdt(property_id, tenant_id, lease_id, entry_date, entry_type, description, amount, source_table, source_id)
    VALUES(prop, tenant_id_var, lease_id_var, m + 4, 'Payment', 'Payment received', -2000, 'payment', payment_id);
    INSERT INTO payment(lease_id, paid_on, amount, reference) VALUES(lease_id_var, m + 14, 1000, 'OTHER DEMO REF') RETURNING id INTO payment_id;
    INSERT INTO statement_sdt(property_id, tenant_id, lease_id, entry_date, entry_type, description, amount, source_table, source_id)
    VALUES(prop, tenant_id_var, lease_id_var, m + 14, 'Payment', 'Payment received', -1000, 'payment', payment_id);

    SELECT id INTO service_type_var FROM service_type WHERE name = 'Water' LIMIT 1;
    INSERT INTO service_charge(lease_id, service_type_id, billing_period, amount) VALUES(lease_id_var, service_type_var, m, 350) RETURNING id INTO service_id;
    INSERT INTO statement_sdt(property_id, tenant_id, lease_id, entry_date, entry_type, description, amount, source_table, source_id)
    VALUES(prop, tenant_id_var, lease_id_var, m + 23, 'Service', 'Water', 350, 'service_charge', service_id);
    SELECT id INTO service_type_var FROM service_type WHERE name = 'Electricity' LIMIT 1;
    INSERT INTO service_charge(lease_id, service_type_id, billing_period, amount) VALUES(lease_id_var, service_type_var, m, 950) RETURNING id INTO service_id;
    INSERT INTO statement_sdt(property_id, tenant_id, lease_id, entry_date, entry_type, description, amount, source_table, source_id)
    VALUES(prop, tenant_id_var, lease_id_var, m + 23, 'Service', 'Electricity', 950, 'service_charge', service_id);

    INSERT INTO property(name, address_line1) VALUES ('Demo Ridge', 'Demo property 2') RETURNING id INTO prop;
    INSERT INTO tenant(full_name, email) VALUES ('Demo Tenant B', 'tenant-b@example.invalid') RETURNING id INTO tenant_id_var;
    INSERT INTO lease(property_id, tenant_id, start_date, end_date) VALUES(prop, tenant_id_var, prev, (m + interval '1 month' - interval '1 day')::date) RETURNING id INTO lease_id_var;
    INSERT INTO rent_rate(lease_id, effective_from, amount) VALUES(lease_id_var, m, 7500) RETURNING id INTO rate_id;
    INSERT INTO statement_sdt(property_id, tenant_id, lease_id, entry_date, entry_type, description, amount, source_table, source_id)
    VALUES(prop, tenant_id_var, lease_id_var, m, 'Rent', 'Rent', 7500, 'rent_rate', rate_id);
    INSERT INTO payment(lease_id, paid_on, amount, reference) VALUES(lease_id_var, m + 1, 7500, 'RIDGE') RETURNING id INTO payment_id;
    INSERT INTO statement_sdt(property_id, tenant_id, lease_id, entry_date, entry_type, description, amount, source_table, source_id)
    VALUES(prop, tenant_id_var, lease_id_var, m + 1, 'Payment', 'Payment received', -7500, 'payment', payment_id);
    SELECT id INTO service_type_var FROM service_type WHERE name = 'Water' LIMIT 1;
    INSERT INTO service_charge(lease_id, service_type_id, billing_period, amount) VALUES(lease_id_var, service_type_var, m, 420) RETURNING id INTO service_id;
    INSERT INTO statement_sdt(property_id, tenant_id, lease_id, entry_date, entry_type, description, amount, source_table, source_id)
    VALUES(prop, tenant_id_var, lease_id_var, m + 23, 'Service', 'Water', 420, 'service_charge', service_id);
END $$;
