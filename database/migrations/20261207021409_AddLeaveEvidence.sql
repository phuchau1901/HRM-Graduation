START TRANSACTION;

CREATE TABLE `leave_evidences` (
    `id` bigint NOT NULL AUTO_INCREMENT,
    `leave_request_id` bigint NOT NULL,
    `file_name` varchar(180) CHARACTER SET utf8mb4 NOT NULL,
    `content_type` varchar(40) CHARACTER SET utf8mb4 NOT NULL,
    `length` int NOT NULL,
    `content` mediumblob NOT NULL,
    `sha256` varchar(64) CHARACTER SET utf8mb4 NOT NULL,
    `uploaded_by` varchar(100) CHARACTER SET utf8mb4 NOT NULL,
    `uploaded_at_utc` datetime(6) NOT NULL,
    `leave_status_at_upload` varchar(30) CHARACTER SET utf8mb4 NOT NULL,
    CONSTRAINT `PK_leave_evidences` PRIMARY KEY (`id`),
    CONSTRAINT `FK_leave_evidences_leave_requests_leave_request_id` FOREIGN KEY (`leave_request_id`) REFERENCES `leave_requests` (`id`) ON DELETE RESTRICT,
    CONSTRAINT `FK_leave_evidences_users_uploaded_by` FOREIGN KEY (`uploaded_by`) REFERENCES `users` (`user_id`) ON DELETE RESTRICT
) CHARACTER SET=utf8mb4;

CREATE UNIQUE INDEX `IX_leave_evidences_leave_request_id_sha256` ON `leave_evidences` (`leave_request_id`, `sha256`);

CREATE INDEX `IX_leave_evidences_uploaded_by` ON `leave_evidences` (`uploaded_by`);

INSERT INTO `__EFMigrationsHistory` (`MigrationId`, `ProductVersion`)
VALUES ('20261207021409_AddLeaveEvidence', '8.0.13');

COMMIT;

