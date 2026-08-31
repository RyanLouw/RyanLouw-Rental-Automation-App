ALTER TABLE property_service_pdf_profile
DROP CONSTRAINT IF EXISTS ck_property_service_pdf_profile_key;

ALTER TABLE property_service_pdf_profile
ADD CONSTRAINT ck_property_service_pdf_profile_key CHECK (service_key IN (
    'electricity', 'water', 'sewerage', 'refuse',
    'basic_electricity', 'basic_water', 'basic_sewerage',
    'property_rates_residential', 'property_rates_rebate', 'property_rates_residential_rebate',
    'levy', 'csos', 'hoa', 'security_levy', 'communal_electricity', 'communal_water',
    'electricity_demand_charge', 'electricity_surcharge', 'electricity_basic_charge'
));
