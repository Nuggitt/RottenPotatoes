-- Backup-bruger til make db-backup. Kun lokalt: køres af make db-users efter 01_users_and_privileges.sql.
--
-- I Azure Database for MySQL tager Azure selv automatiske backups, og admin-brugeren har ikke
-- SHOW_ROUTINE og kan derfor ikke give den videre. Derfor ligger brugeren i sit eget script.
--
-- Det, mysqldump kræver for at dumpe tabeller, views, triggers, events og procedures/functions.
-- Kan ikke ændre data. SHOW_ROUTINE er en global rettighed, der kun giver lov til at LÆSE
-- definitionen af procedures/functions (de er oprettet af root og ellers skjult for andre).
CREATE USER IF NOT EXISTS 'rp_backup'@'%' IDENTIFIED BY '{{RP_BACKUP_PASSWORD}}';
ALTER USER 'rp_backup'@'%' IDENTIFIED BY '{{RP_BACKUP_PASSWORD}}';
REVOKE ALL PRIVILEGES, GRANT OPTION FROM 'rp_backup'@'%';
GRANT SELECT, SHOW VIEW, TRIGGER, EVENT, LOCK TABLES ON rotten_potatoes.* TO 'rp_backup'@'%';
GRANT SHOW_ROUTINE ON *.* TO 'rp_backup'@'%';

-- Kontrol (kør som root):  SHOW GRANTS FOR 'rp_backup'@'%';
