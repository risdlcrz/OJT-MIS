<template>
    <section class="content">

        <!-- Tabs -->
        <div class="btn-group mb-3" role="group" aria-label="Applicants view switcher">
            <button
                type="button"
                class="btn"
                :class="activeTab === 'list' ? 'btn-primary' : 'btn-outline-primary'"
                @click="setTab('list')"
            >
                <i class="far fa-file mr-1"></i>
                List of Applicants
            </button>
            <button
                type="button"
                class="btn"
                :class="activeTab === 'schedule' ? 'btn-primary' : 'btn-outline-primary'"
                @click="setTab('schedule')"
            >
                <i class="fas fa-calendar-alt mr-1"></i>
                Schedule Orientation
            </button>
        </div>


        <!-- ================= LIST OF APPLICANTS TAB ================= -->
        <div v-if="activeTab === 'list'">
            <div class="card modern-card">

                <!-- Card Header -->
                <div class="card-header modern-card-header">
                    <div>
                        <h3 class="card-title">List of Applicants</h3>
                    </div>

                    <div class="card-tools d-flex align-items-center gap-2">
                        <input
                            v-model="applicantSearch"
                            type="search"
                            class="form-control form-control-sm"
                            style="max-width: 240px"
                            placeholder="Search name, no., program"
                            aria-label="Search applicants"
                        />
                        <button
                            id="addApplicantBtn"
                            type="button"
                            class="btn btn-primary btn-sm modern-btn"
                            @click="isApplicantModalOpen = true"
                        >
                            <i class="fas fa-plus"></i>
                            Add Applicant
                        </button>
                    </div>
                </div>

                <!-- Card Body -->
                <div class="card-body">
                    <div class="applicant-table-scroll" role="region" aria-label="Applicants list">
                        <table id="example1" class="table table-hover modern-table ojt-table">
                            <thead class="text-center">
                                <tr>
                                    <th>APPLICANT NO.</th>
                                    <th>LAST NAME</th>
                                    <th>FIRST NAME</th>
                                    <th>PROGRAM</th>
                                    <th>REQUIREMENTS</th>
                                    <th>STATUS</th>
                                    <th>ACTIONS</th>
                                </tr>
                            </thead>

                            <tbody>
                                <tr
                                    v-for="applicant in displayApplicants"
                                    :key="applicant.applicantNo"
                                >
                                    <td class="text-dark">{{ applicant.applicantNo }}</td>

                                    <td class="text-dark">{{ applicant.lastName }}</td>

                                    <td class="text-dark">{{ applicant.firstName }}</td>

                                    <td class="text-dark">
                                        {{
                                            applicant.program ||
                                            applicant.educationLevel ||
                                            ''
                                        }}
                                    </td>

                                    <!-- Requirements -->
                                    <td>
                                        <button
                                            type="button"
                                            class="btn btn-orange-action btn-sm req-btn"
                                            @click="openRequirementsModal(applicant)"
                                        >
                                            <i class="fas fa-list-ul"></i>

                                            <span class="req-count badge badge-light text-dark">
                                                {{ reqCount(applicant) }}/6
                                            </span>
                                        </button>
                                    </td>

                                    <!-- Status -->
                                    <td>
                                        <span
                                            class="badge"
                                            :class="statusInfo(applicant).badgeClass"
                                        >
                                            {{ statusInfo(applicant).label }}
                                        </span>
                                    </td>

                                    <!-- Actions -->
                                    <td>
                                        <div class="btn-group action-dropdown">

                                            <button
                                                type="button"
                                                class="btn btn-outline-secondary btn-sm dropdown-toggle"
                                                @click.stop="toggleDropdown(applicant.applicantNo, $event)"
                                            >
                                                Actions
                                            </button>

                                            <Teleport to="body">
                                                <div
                                                    v-if="openDropdown === applicant.applicantNo"
                                                    class="dropdown-menu dropdown-menu-right show applicant-action-menu"
                                                    :style="dropdownStyle"
                                                    @click.stop
                                                >
                                                    <button
                                                        type="button"
                                                        class="dropdown-item"
                                                        @click="openHire(applicant)"
                                                    >
                                                        <i class="fas fa-user-check"></i>
                                                        Hire
                                                    </button>

                                                    <button
                                                        type="button"
                                                        class="dropdown-item"
                                                        @click="viewApplicantDetails(applicant)"
                                                    >
                                                        <i class="fas fa-eye"></i>
                                                        View
                                                    </button>

                                                    <button
                                                        type="button"
                                                        class="dropdown-item text-danger"
                                                        @click="deleteApplicant(applicant)"
                                                    >
                                                        <i class="fas fa-trash"></i>
                                                        Delete
                                                    </button>
                                                </div>
                                            </Teleport>
                                        </div>
                                    </td>
                                </tr>

                                <!-- Empty State -->
                                <tr v-if="displayApplicants.length === 0">
                                    <td
                                        colspan="7"
                                        class="text-center text-muted py-4"
                                    >
                                        {{ applicantSearch.trim() ? 'No applicants match your search.' : 'No applicants saved yet.' }}
                                    </td>
                                </tr>
                            </tbody>
                        </table>
                    </div>
                    <TablePager
                        :page="applicantsPage"
                        :page-size="applicantsPageSize"
                        :total="applicantsTotal"
                        :total-pages="applicantsTotalPages"
                        :disabled="applicantsLoading"
                        @change="goToApplicantsPage"
                    />
                </div>
            </div>
        </div>


        <!-- ================= SCHEDULE ORIENTATION TAB ================= -->
        <div v-if="activeTab === 'schedule'">
            <div class="card modern-card">

                <div class="card-header modern-card-header">
                    <div>
                        <h3 class="card-title">Schedule Orientation</h3>
                    </div>
                </div>

                <div class="card-body">
                    <div class="applicant-table-scroll" role="region" aria-label="Schedule orientation list">
                        <table id="example2" class="table table-hover modern-table ojt-table">
                            <thead class="text-center">
                                <tr>
                                    <th>OJT NO.</th>
                                    <th>LAST NAME</th>
                                    <th>FIRST NAME</th>
                                    <th>SCHEDULE</th>
                                    <th>REQUEST</th>
                                    <th>ACTION</th>
                                </tr>
                            </thead>

                            <tbody>
                                <tr
                                    v-for="applicant in scheduleCandidates"
                                    :key="applicant.applicantNo"
                                >
                                    <td class="text-dark">{{ applicant.applicantNo }}</td>
                                    <td class="text-dark">{{ applicant.lastName }}</td>
                                    <td class="text-dark">{{ applicant.firstName }}</td>
                                    <td class="text-dark">{{ scheduleLabel(applicant) }}</td>
                                    <td class="text-dark">{{ applicant.requestNoLabel || (applicant.orientation && applicant.orientation.office) || '-' }}</td>
                                    <td>
                                        <div class="d-flex justify-content-center" style="gap: 6px">
                                            <button
                                                type="button"
                                                class="btn btn-outline-primary btn-sm d-inline-flex flex-column align-items-center p-2"
                                                style="min-width: 60px"
                                                @click="openScheduleModal(applicant)"
                                            >
                                                <i class="fas fa-calendar-plus fa-lg mb-1"></i>
                                                <span style="font-size: 0.7rem; font-weight: bold; text-transform: uppercase">Assign</span>
                                            </button>

                                            <button
                                                v-if="applicant.orientation && applicant.orientation.date"
                                                type="button"
                                                class="btn btn-outline-success btn-sm d-inline-flex flex-column align-items-center p-2"
                                                style="min-width: 60px"
                                                @click="confirmOrientation(applicant)"
                                            >
                                                <i class="fas fa-check fa-lg mb-1"></i>
                                                <span style="font-size: 0.7rem; font-weight: bold; text-transform: uppercase">Confirm</span>
                                            </button>

                                            <button
                                                type="button"
                                                class="btn btn-outline-info btn-sm d-inline-flex flex-column align-items-center p-2"
                                                style="min-width: 60px"
                                                @click="viewApplicantDetails(applicant)"
                                            >
                                                <i class="fas fa-eye fa-lg mb-1"></i>
                                                <span style="font-size: 0.7rem; font-weight: bold; text-transform: uppercase">View</span>
                                            </button>
                                        </div>
                                    </td>
                                </tr>

                                <!-- Empty State -->
                                <tr v-if="scheduleCandidates.length === 0">
                                    <td colspan="6" class="text-center text-muted py-4">
                                        No applicants ready for orientation yet.
                                    </td>
                                </tr>
                            </tbody>
                        </table>
                    </div>
                </div>
            </div>
        </div>


        <!-- ================= ADD APPLICANT MODAL ================= -->
        <div
            id="ojtModal"
            class="modal fade applicant-modal"
            :class="{ show: isApplicantModalOpen }"
            :style="{
                display: isApplicantModalOpen ? 'block' : 'none'
            }"
            tabindex="-1"
            role="dialog"
            :aria-hidden="!isApplicantModalOpen"
        >
            <div
                class="modal-dialog modal-xl modal-dialog-centered modal-dialog-scrollable applicant-modal-dialog"
                role="document"
            >
                <div class="modal-content modern-modal">

                    <div class="modal-header modern-modal-header">
                        <h5 class="modal-title font-weight-bold">
                            OJT Applicant Form
                        </h5>

                        <button
                            type="button"
                            class="close"
                            aria-label="Close"
                            @click="isApplicantModalOpen = false"
                        >
                            <span aria-hidden="true">&times;</span>
                        </button>
                    </div>

                    <form
                        id="ojtForm"
                        @submit.prevent="saveApplicant"
                    >
                        <div class="modal-body p-4" style="overflow-y: auto;">

                            <small class="section-title">
                                Personal Information
                            </small>

                            <hr class="section-divider" />

                            <!-- FIRST + MIDDLE + LAST NAME -->
                            <div class="row">

                                <!-- First Name -->
                                <div class="col-md-4 mb-3">
                                    <label>First Name</label>

                                    <input
                                        id="firstName"
                                        type="text"
                                        class="form-control"
                                        placeholder="First Name"
                                        required
                                    />
                                </div>

                                <!-- Middle Name -->
                                <div class="col-md-4 mb-3">
                                    <label>Middle Name</label>

                                    <input
                                        id="middleName"
                                        type="text"
                                        class="form-control"
                                        placeholder="Middle Name"
                                    />
                                </div>

                                <!-- Last Name -->
                                <div class="col-md-4 mb-3">
                                    <label>Last Name</label>

                                    <input
                                        id="lastName"
                                        type="text"
                                        class="form-control"
                                        placeholder="Last Name"
                                        required
                                    />
                                </div>
                            </div>

                            <div class="row">
                                <div class="col-md-12 mb-3">
                                    <label>Suffix</label>

                                    <input
                                        id="suffix"
                                        type="text"
                                        class="form-control"
                                        placeholder="Jr., Sr., III"
                                    />
                                </div>
                            </div>

                            <div class="row">

                                <!-- Email -->
                                <div class="col-md-8 mb-3">
                                    <label>Email Address</label>

                                    <input
                                        id="email"
                                        type="email"
                                        class="form-control"
                                        placeholder="email@example.com"
                                    />
                                </div>

                                <!-- Contact -->
                                <div class="col-md-4 mb-3">
                                    <label>Contact Number</label>

                                    <input
                                        id="contactNumber"
                                        type="text"
                                        class="form-control"
                                        placeholder="0912..."
                                    />
                                </div>
                            </div>

                            <div class="row">
                                <div class="col-md-12 mb-4">
                                    <label>House Address</label>
                                    <div class="row g-2">
                                        <div class="col-md-6">
                                            <select
                                                v-model="addr.region"
                                                class="form-control"
                                                :disabled="isSavingApplicant || addrLoading.regions"
                                                @change="onRegionChange"
                                            >
                                                <option value="">{{ addrLoading.regions ? 'Loading regions...' : 'Region' }}</option>
                                                <option v-for="item in addrOptions.regions" :key="item.code" :value="item.code">{{ item.name }}</option>
                                            </select>
                                        </div>
                                        <div class="col-md-6">
                                            <select
                                                v-model="addr.province"
                                                class="form-control"
                                                :disabled="isSavingApplicant || !addr.region || addrLoading.provinces"
                                                @change="onProvinceChange"
                                            >
                                                <option value="">{{ addrLoading.provinces ? 'Loading...' : 'Province / District' }}</option>
                                                <option v-for="item in addrOptions.provinces" :key="item.code" :value="item.code">{{ item.name }}</option>
                                            </select>
                                        </div>
                                        <div class="col-md-6">
                                            <select
                                                v-model="addr.city"
                                                class="form-control"
                                                :disabled="isSavingApplicant || !addr.province || addrLoading.cities"
                                                @change="onCityChange"
                                            >
                                                <option value="">{{ addrLoading.cities ? 'Loading...' : 'City / Municipality' }}</option>
                                                <option v-for="item in addrOptions.cities" :key="item.code" :value="item.code">{{ item.name }}</option>
                                            </select>
                                        </div>
                                        <div class="col-md-6">
                                            <select
                                                v-model="addr.barangay"
                                                class="form-control"
                                                :disabled="isSavingApplicant || !addr.city || addrLoading.barangays"
                                            >
                                                <option value="">{{ addrLoading.barangays ? 'Loading...' : 'Barangay' }}</option>
                                                <option v-for="item in addrOptions.barangays" :key="item.code" :value="item.code">{{ item.name }}</option>
                                            </select>
                                        </div>
                                        <div class="col-12">
                                            <input
                                                v-model.trim="addr.street"
                                                type="text"
                                                class="form-control"
                                                maxlength="200"
                                                placeholder="Street / Building (optional)"
                                                :disabled="isSavingApplicant"
                                            />
                                        </div>
                                    </div>
                                    <p v-if="composedAddress" class="form-text mb-0 mt-2">{{ composedAddress }}</p>
                                </div>
                            </div>

                            <small class="section-title">
                                Academic Background
                            </small>

                            <hr class="section-divider" />

                            <!-- SCHOOL + COURSE -->
                            <div class="row">

                                <!-- School -->
                                <div class="col-md-6 mb-3">
                                    <label>School Name</label>

                                    <select
                                        id="schoolName"
                                        v-model="selectedSchoolName"
                                        class="form-control"
                                        required
                                        @change="onSchoolChange"
                                    >
                                        <option value="" disabled>
                                            Select School
                                        </option>

                                        <option v-for="school in schools" :key="school.id" :value="school.name">
                                            {{ school.name }}
                                        </option>
                                    </select>
                                </div>

                                <!-- Course / Strand (filtered by the selected school) -->
                                <div class="col-md-6 mb-3">
                                    <label>Course / Strand</label>

                                    <select
                                        id="educationLevel"
                                        v-model="selectedCourseStrand"
                                        class="form-control"
                                        :disabled="!selectedSchoolName"
                                    >
                                        <option value="" disabled>
                                            {{ selectedSchoolName ? 'Select Course / Strand' : 'Select a school first' }}
                                        </option>

                                        <option v-for="option in courseStrandOptions" :key="option" :value="option">
                                            {{ option }}
                                        </option>
                                    </select>
                                </div>
                            </div>

                            <small class="section-title section-title-spacing">
                                Internship Details
                            </small>

                            <hr class="section-divider" />

                            <p class="text-muted small">
                                Internship fields are filled automatically
                                based on the selected school.
                            </p>

                            <!-- COORDINATOR + REQUIRED HOURS -->
                            <div class="row">

                                <!-- Coordinator -->
                                <div class="col-md-8 mb-3">
                                    <label>Coordinator Name</label>

                                    <input
                                        id="coordName"
                                        type="text"
                                        class="form-control coordinator-input"
                                        placeholder="Enter coordinator name"
                                    />
                                </div>

                                <!-- Required Hours -->
                                <div class="col-md-4 mb-3">
                                    <label>Required Hours</label>

                                    <input
                                        id="requiredHours"
                                        type="number"
                                        class="form-control"
                                        min="0"
                                        value="0"
                                    />
                                </div>
                            </div>

                            <!-- Hidden fields -->
                            <input type="hidden" id="dateStarted" />

                            <input type="hidden" id="validUntil" />

                            <small class="section-title section-title-spacing">
                                Guardian Information
                            </small>

                            <hr class="section-divider" />

                            <!-- GUARDIAN NAME + CONTACT -->
                            <div class="row">

                                <!-- Guardian Name -->
                                <div class="col-md-8 mb-4">
                                    <label>Guardian</label>

                                    <input
                                        id="guardianName"
                                        type="text"
                                        class="form-control"
                                        placeholder="Name"
                                    />
                                </div>

                                <!-- Guardian Contact -->
                                <div class="col-md-4 mb-4">
                                    <label>Contact Number</label>

                                    <input
                                        id="guardianContact"
                                        type="text"
                                        class="form-control"
                                        placeholder="0912..."
                                    />
                                </div>
                            </div>
                        </div>

                        <div class="modal-footer border-0 pt-0" style="position: sticky; bottom: 0; background: #fff; z-index: 10;">
                            <button
                                type="submit"
                                id="saveOjtApplicant"
                                class="btn btn-success px-4 modern-btn"
                                :disabled="isSavingApplicant"
                            >
                                <i class="fas fa-save mr-1"></i>
                                <span v-if="isSavingApplicant">Saving...</span>
                                <span v-else>Save</span>
                            </button>

                            <button
                                type="button"
                                class="btn btn-outline-secondary px-4"
                                @click="isApplicantModalOpen = false"
                            >
                                <i class="fas fa-ban mr-1"></i>
                                Cancel
                            </button>
                        </div>
                    </form>
                </div>
            </div>
        </div>


        <!-- ================= REQUIREMENTS MODAL ================= -->
        <div
            id="requirementsModal"
            class="modal fade"
            :class="{ show: isRequirementsModalOpen }"
            :style="{
                display: isRequirementsModalOpen ? 'block' : 'none'
            }"
            tabindex="-1"
            role="dialog"
            :aria-hidden="!isRequirementsModalOpen"
        >
            <div class="modal-dialog modal-dialog-centered modal-lg" role="document">
                <div class="modal-content modern-modal requirements-modal">
                    <div class="modal-header modern-modal-header">
                        <h5 class="modal-title font-weight-bold">
                            Applicant Requirements
                        </h5>
                        <button
                            type="button"
                            class="close"
                            aria-label="Close"
                            @click="closeRequirementsModal"
                        >
                            <span aria-hidden="true">&times;</span>
                        </button>
                    </div>

                    <form @submit.prevent="saveRequirements">
                        <div class="modal-body p-4">
                            <p class="text-muted">
                                Applicant No.:
                                <strong>{{ reqModalApplicantNo }}</strong>
                            </p>

                            <div
                                v-for="(label, idx) in reqLabels"
                                :key="label"
                                class="form-check mb-3"
                            >
                                <input
                                    :id="`requirement-${idx}`"
                                    v-model="reqChecks[idx]"
                                    type="checkbox"
                                    class="form-check-input"
                                />
                                <label
                                    class="form-check-label"
                                    :for="`requirement-${idx}`"
                                >
                                    {{ label }}
                                </label>
                            </div>
                        </div>

                        <div class="modal-footer border-0 pt-0">
                            <button type="submit" class="btn btn-success px-4 modern-btn">
                                <i class="fas fa-save mr-1"></i>
                                Save Requirements
                            </button>
                            <button
                                type="button"
                                class="btn btn-outline-secondary px-4"
                                @click="closeRequirementsModal"
                            >
                                Cancel
                            </button>
                        </div>
                    </form>
                </div>
            </div>
        </div>


        <!-- ================= HIRE MODAL ================= -->
        <div
            id="hireModal"
            class="modal fade action-side-panel"
            :class="{ show: isHireModalOpen }"
            :style="{
                display: isHireModalOpen ? 'block' : 'none'
            }"
            tabindex="-1"
            role="dialog"
            :aria-hidden="!isHireModalOpen"
        >
            <div class="modal-dialog modal-dialog-centered" role="document">
                <div class="modal-content modern-modal">
                    <div class="modal-header modern-modal-header">
                        <h5 class="modal-title font-weight-bold">
                            Hire Applicant
                        </h5>
                        <button
                            type="button"
                            class="close"
                            aria-label="Close"
                            @click="closeHireModal"
                        >
                            <span aria-hidden="true">&times;</span>
                        </button>
                    </div>

                    <form @submit.prevent="submitHire">
                        <div class="modal-body p-4" style="overflow-y: auto;">
                            <p class="text-muted">
                                Applicant No.:
                                <strong>{{ hireApplicantNo }}</strong>
                            </p>

                            <div v-if="!hireRequestNo" class="alert alert-warning">
                                No applicant request assigned. Assign one in Schedule Orientation first.
                            </div>

                            <div v-else class="form-group">
                                <label>Applicant Request</label>
                                <input
                                    type="text"
                                    class="form-control"
                                    :value="hireRequestLabel"
                                    readonly
                                />
                            </div>

                            <div class="form-group">
                                <label for="hireDate">
                                    Hire Date <span class="text-danger">*</span>
                                </label>
                                <input
                                    id="hireDate"
                                    v-model="hireDate"
                                    type="date"
                                    class="form-control"
                                    :disabled="isHiring"
                                    required
                                />
                            </div>

                            <div class="form-group">
                                <label for="hireDuration">
                                    OJT Duration (hours)
                                </label>
                                <input
                                    id="hireDuration"
                                    v-model.number="hireDuration"
                                    type="number"
                                    min="1"
                                    max="29280"
                                    class="form-control"
                                    :disabled="isHiring"
                                    required
                                />
                                <div class="form-text text-muted">
                                    Total hours required. End date is calculated by dividing hours by 8 (hours per working day), excluding weekends and optionally Fridays.
                                </div>
                            </div>

                            <div class="form-check mb-3">
                                <input
                                    id="hireExcludeFriday"
                                    v-model="hireExcludeFriday"
                                    class="form-check-input"
                                    type="checkbox"
                                    :disabled="isHiring"
                                />
                                <label class="form-check-label" for="hireExcludeFriday">
                                    <strong>Exclude Fridays</strong> from the day count
                                    <span class="text-muted d-block small">
                                        Turn this on if Fridays should not be counted.
                                    </span>
                                </label>
                            </div>

                            <!-- Preview of the computed dates, before saving -->
                            <div class="card bg-light border-0">
                                <div class="card-body py-3">
                                    <h6 class="text-uppercase text-muted small mb-2">
                                        Estimated OJT Schedule
                                    </h6>
                                    <div v-if="hireEstimate" class="row text-center">
                                        <div class="col-4">
                                            <div class="text-muted small">Start Date</div>
                                            <div class="fw-bold">{{ hireEstimate.startDate }}</div>
                                        </div>
                                        <div class="col-4">
                                            <div class="text-muted small">End Date</div>
                                            <div class="fw-bold">{{ hireEstimate.endDate }}</div>
                                        </div>
                                        <div class="col-4">
                                            <div class="text-muted small">Working Days</div>
                                            <div class="fw-bold">{{ hireEstimate.durationDays }}</div>
                                        </div>
                                    </div>
                                    <div v-else class="text-muted small fst-italic">
                                        Pick a hire date and duration to see the
                                        estimated start and end date.
                                    </div>
                                </div>
                            </div>

                            <div v-if="hireError" class="alert alert-danger mt-3 mb-0">
                                {{ hireError }}
                            </div>
                        </div>

                        <div class="modal-footer border-0 pt-0" style="position: sticky; bottom: 0; background: #fff; z-index: 10;">
                            <button type="submit" class="btn btn-success px-4 modern-btn" :disabled="isHiring">
                                <i class="fas fa-user-check mr-1"></i>
                                {{ isHiring ? 'Hiring...' : 'Confirm Hire' }}
                            </button>
                            <button
                                type="button"
                                class="btn btn-outline-secondary px-4"
                                @click="closeHireModal"
                            >
                                Cancel
                            </button>
                        </div>
                    </form>
                </div>
            </div>
        </div>


        <!-- ================= VIEW MODAL ================= -->
        <div
            id="viewModal"
            class="modal fade action-side-panel"
            :class="{ show: isViewModalOpen }"
            :style="{
                display: isViewModalOpen ? 'block' : 'none'
            }"
            tabindex="-1"
            role="dialog"
            :aria-hidden="!isViewModalOpen"
        >
            <div class="modal-dialog modal-dialog-centered modal-lg" role="document">

                <div
                    v-if="viewApplicantData"
                    class="modal-content modern-modal"
                >

                    <div class="modal-header modern-modal-header">
                        <h5 class="modal-title font-weight-bold">
                            Applicant Details
                        </h5>

                        <button
                            type="button"
                            class="close"
                            aria-label="Close"
                            @click="closeViewModal"
                        >
                            <span aria-hidden="true">&times;</span>
                        </button>
                    </div>

                    <div class="modal-body p-4 swal-details">

                        <h4 class="swal-detail-title">
                            {{ viewApplicantData.applicantNo }}
                        </h4>

                        <p>
                            <strong>Name:</strong>
                            {{ fullName(viewApplicantData) }}
                        </p>

                        <p>
                            <strong>Email:</strong>
                            {{ viewApplicantData.email || '-' }}
                        </p>

                        <p>
                            <strong>Contact:</strong>
                            {{ viewApplicantData.contactNumber || '-' }}
                        </p>

                        <p>
                            <strong>Address:</strong>
                            {{ viewApplicantData.houseAddress || '-' }}
                        </p>

                        <hr />

                        <p>
                            <strong>Guardian:</strong>
                            {{ viewApplicantData.guardianName || '-' }}
                            ({{ viewApplicantData.guardianContact || '-' }})
                        </p>

                        <p>
                            <strong>School:</strong>
                            {{ viewApplicantData.schoolName || '-' }}
                        </p>

                        <p>
                            <strong>Education Level:</strong>
                            {{ viewApplicantData.educationLevel || '-' }}
                        </p>

                        <p>
                            <strong>Program:</strong>
                            {{ viewApplicantData.program || '-' }}
                        </p>

                        <hr />

                        <p>
                            <strong>Coordinator:</strong>
                            {{ viewApplicantData.coordName || '-' }}
                        </p>

                        <p>
                            <strong>Required Hours:</strong>
                            {{ viewApplicantData.requiredHours || '-' }}
                        </p>

                        <p>
                            <strong>Request Number:</strong>
                            {{ viewApplicantData.requestNo || '-' }}
                        </p>

                        <p>
                            <strong>Office:</strong>
                            {{ viewApplicantData.applicantOffice || '-' }}
                        </p>

                        <p>
                            <strong>Remarks:</strong>
                            {{ viewApplicantData.remarks || '-' }}
                        </p>

                        <p>
                            <strong>Action Date:</strong>
                            {{ viewApplicantData.actionDate || '-' }}
                        </p>

                        <template v-if="viewApplicantData.orientation">
                            <hr />
                            <p>
                                <strong>Orientation Date:</strong>
                                {{ viewApplicantData.orientation.date || '-' }}
                            </p>
                            <p>
                                <strong>Orientation Time:</strong>
                                {{ viewApplicantData.orientation.time || '-' }}
                            </p>
                            <p>
                                <strong>Orientation Request:</strong>
                                {{ viewApplicantData.orientation.office || '-' }}
                            </p>
                            <p>
                                <strong>Orientation Confirmed:</strong>
                                {{ viewApplicantData.orientation.confirmed ? 'Yes' : 'No' }}
                            </p>
                        </template>

                        <hr />

                        <strong>Requirements</strong>

                        <ul class="swal-detail-list">
                            <li
                                v-for="(label, idx) in reqLabels"
                                :key="idx"
                            >
                                <strong>{{ label }}</strong>:

                                <span
                                    :class="
                                        (viewApplicantData.requirements || [])[idx]
                                            ? 'req-status provided'
                                            : 'req-status missing'
                                    "
                                >
                                    {{
                                        (viewApplicantData.requirements || [])[idx]
                                            ? 'Provided'
                                            : 'Missing'
                                    }}
                                </span>
                            </li>
                        </ul>

                        <hr />

                        <p>
                            <strong>Workflow:</strong>

                            <span
                                class="badge"
                                :class="statusInfo(viewApplicantData).badgeClass"
                            >
                                {{ statusInfo(viewApplicantData).label }}
                            </span>
                        </p>
                    </div>

                    <div class="modal-footer border-0 pt-0" style="position: sticky; bottom: 0; background: #fff; z-index: 10;">
                        <button
                            type="button"
                            class="btn btn-outline-secondary px-4"
                            @click="closeViewModal"
                        >
                            Close
                        </button>
                    </div>
                </div>
            </div>
        </div>


<!-- ================= SCHEDULE ORIENTATION MODAL ================= -->
        <div
            id="scheduleModal"
            class="modal fade"
            :class="{ show: isScheduleModalOpen }"
            :style="{
                display: isScheduleModalOpen ? 'block' : 'none'
            }"
            tabindex="-1"
            role="dialog"
            :aria-hidden="!isScheduleModalOpen"
        >
            <div class="modal-dialog modal-dialog-centered schedule-modal-dialog" role="document">
                <div class="modal-content modern-modal">
                    <div class="modal-header modern-modal-header py-2">
                        <h5 class="modal-title font-weight-bold mb-0">
                            Assign Orientation Schedule
                        </h5>
                        <button
                            type="button"
                            class="close"
                            aria-label="Close"
                            @click="closeScheduleModal"
                        >
                            <span aria-hidden="true">&times;</span>
                        </button>
                    </div>

                    <form @submit.prevent="saveSchedule">
                        <div class="modal-body py-3 px-3">
                            <p class="text-muted small mb-2">
                                Applicant No.:
                                <strong>{{ schedApplicantNo }}</strong>
                            </p>

                            <div class="form-row">
                                <div class="form-group col-md-6 mb-2">
                                    <label for="orientationDate">Date</label>
                                    <input
                                        id="orientationDate"
                                        v-model="orientationDate"
                                        type="date"
                                        class="form-control"
                                        required
                                    />
                                </div>
                                <div class="form-group col-md-6 mb-2">
                                    <label for="orientationTime">Time</label>
                                    <input
                                        id="orientationTime"
                                        v-model="orientationTime"
                                        type="time"
                                        class="form-control"
                                    />
                                </div>
                                <div class="form-group col-12 mb-0">
                                    <label for="orientationRequest">Applicant Request</label>
                                    <select
                                        id="orientationRequest"
                                        v-model="orientationRequestNo"
                                        class="form-control"
                                        required
                                    >
                                        <option value="" disabled>
                                            {{ requestsLoading ? 'Loading requests...' : (availableRequests.length ? 'Select request' : 'No available requests') }}
                                        </option>
                                        <option
                                            v-for="request in availableRequests"
                                            :key="request.id"
                                            :value="request.id"
                                        >
                                            #{{ request.id }} — {{ request.officeName }} ({{ request.remaining }} slot{{ request.remaining === 1 ? '' : 's' }} left)
                                        </option>
                                    </select>
                                </div>
                            </div>
                        </div>

                        <div class="modal-footer border-0 py-2">
                            <button type="submit" class="btn btn-primary px-3 modern-btn">
                                Save Schedule
                            </button>
                            <button
                                type="button"
                                class="btn btn-outline-secondary px-4"
                                @click="closeScheduleModal"
                            >
                                Cancel
                            </button>
                        </div>
                    </form>
                </div>
            </div>
        </div>


        <!-- Backdrop (side panels have none) -->
        <div
            v-if="anyModalOpen && !isHireModalOpen && !isViewModalOpen"
            class="modal-backdrop fade show"
            @click="closeAllModals"
        ></div>

    </section>
</template>


<script setup>
import { replaceUrl } from '@/utils/navigation'
import {
    onMounted,
    onBeforeUnmount,
    ref,
    watch,
    computed,
    inject,
    reactive
} from 'vue'

import { applicantsAPI, getApiErrorMessage, internRequestsAPI, schoolsAPI } from '@/services/api'
import { usePagedList } from '@/utils/paging'
import TablePager from '@/components/TablePager.vue'
import { findSchool, isMoaExpired, moaBlockedMessage, MOA_BLOCKED_TITLE } from '@/utils/moa'

import '../assets/css/Applicants.css'

const dialog = inject('dialog')
const { showAlert, showConfirm } = dialog || {}

/* Schools loaded from API for the school dropdown */
const schools = ref([])

/* Selected school (by name) and the Course/Strand choices it offers.
   These drive the cascading Course/Strand dropdown: when the school
   changes, the choices are rebuilt from that school's CollegeCourses
   and SeniorHighSchoolStrands (stored in the Schools table as JSON). */
const selectedSchoolName = ref('')
const selectedCourseStrand = ref('')
const courseStrandOptions = ref([])

/**
 * Normalises a school's stored offering value into a plain string array.
 * The API normally returns real arrays (the EF value converter deserialises
 * the JSON column), but this also tolerates JSON strings ('["A","B"]') and
 * CSV strings ('A,B') for older/raw records.
 */
function parseSchoolList(value) {
    if (Array.isArray(value)) {
        return value.map(item => String(item).trim()).filter(Boolean)
    }

    if (typeof value === 'string') {
        const text = value.trim()
        if (!text) return []

        if (text.startsWith('[')) {
            try {
                const parsed = JSON.parse(text)
                if (Array.isArray(parsed)) {
                    return parsed.map(item => String(item).trim()).filter(Boolean)
                }
            } catch {
                /* Not valid JSON; fall through and treat it as CSV. */
            }
        }

        return text.split(',').map(item => item.trim()).filter(Boolean)
    }

    return []
}

/**
 * Rebuild the Course/Strand choices from the selected school's stored
 * offerings (CollegeCourses + SeniorHighSchoolStrands). The previous
 * selection is always cleared because it may not exist for the new school.
 */
function onSchoolChange() {
    selectedCourseStrand.value = ''

    const school = schools.value.find(s => s.name === selectedSchoolName.value)

    if (!school) {
        courseStrandOptions.value = []
        return
    }

    const courses = parseSchoolList(school.collegeCourses)
    const strands = parseSchoolList(school.seniorHighSchoolStrands)

    // Merge both lists and drop duplicates while keeping their order.
    courseStrandOptions.value = [...new Set([...courses, ...strands])]
}

/* Which tab is showing: 'list' (List of Applicants) or 'schedule'
   (Schedule Orientation). No routing involved, just local state. */
const activeTab = ref('list')


/* The tab follows the URL: "#schedule" opens Schedule Orientation.
   The sidebar links use this. */
function readTabFromUrl() {
    activeTab.value =
        window.location.hash === '#schedule' ? 'schedule' : 'list'
}

function setTab(tab) {
    activeTab.value = tab

    const url =
        window.location.pathname +
        (tab === 'schedule' ? '#schedule' : '')

    replaceUrl(url)

    /* replaceUrl does not fire hashchange; tell the sidebar (BaseLayout)
       so its highlight and breadcrumb update. */
    window.dispatchEvent(new HashChangeEvent('hashchange'))
}


const reqLabels = [
    'Certificate of Good Moral',
    'One copy of School Registration Form (Certified by School Registrar)',
    'Two copies of most recent 1x1 ID picture with white background',
    'Medical Certificate',
    'COA Training Program Agreement',
    'Parent/Guardian consent with a photocopy of valid ID'
]


const isApplicantModalOpen = ref(false)

const isSavingApplicant = ref(false)

/* List tab: one page of applicants not yet hired. The server does the
   filtering (view "list"), the search and the paging. */
const {
    items: applicants,
    total: applicantsTotal,
    page: applicantsPage,
    pageSize: applicantsPageSize,
    totalPages: applicantsTotalPages,
    search: applicantSearch,
    loading: applicantsLoading,
    load: loadApplicantPage,
    goTo: goToApplicantsPage
} = usePagedList(
    (params) => applicantsAPI.getPage({ ...params, view: 'list' }),
    {
        onError: (error) => {
            console.error('Failed to load applicants:', error)
            applicants.value = []
        }
    }
)

const displayApplicants = applicants

/* Schedule tab: applicants accepted but not yet confirmed for orientation
   (view "schedule"). Loaded whole: it is a short, working list. */
const scheduleCandidates = ref([])

/* An applicant on the current list page or in the schedule list. */
function findApplicant(applicantNo) {
    return applicants.value.find(a => a.applicantNo === applicantNo) ||
        scheduleCandidates.value.find(a => a.applicantNo === applicantNo)
}

const openDropdown = ref(null)

const dropdownStyle = ref({})


/* ---- Requirements state ---- */

const isRequirementsModalOpen = ref(false)

const reqModalApplicantNo = ref(null)

const reqChecks = ref([false, false, false, false, false, false])


/* ---- Hire state ---- */

const isHireModalOpen = ref(false)

const hireApplicantNo = ref(null)

/** Id of the request assigned in Schedule Orientation. */
const hireRequestNo = ref('')

const hireRequestLabel = computed(() => {
    const request = availableRequests.value.find(
        r => Number(r.id) === Number(hireRequestNo.value)
    )
    return request
        ? `#${request.id} — ${request.officeName}`
        : (hireRequestNo.value ? `#${hireRequestNo.value}` : '')
})

const hireDate = ref('')

/** Length of the OJT in working days. */
const hireDuration = ref(60)

/** When true, Fridays are not counted. */
const hireExcludeFriday = ref(true)

/** Result of /api/applicants/estimate-dates for the live preview. */
const hireEstimate = ref(null)

const hireError = ref('')
const isHiring = ref(false)

/** Only the intern requests that still have open slots. */
const availableRequests = ref([])

const PSGC = 'https://psgc.gitlab.io/api'
const addr = reactive({ region: '', province: '', city: '', barangay: '', street: '' })
const addrOptions = reactive({ regions: [], provinces: [], cities: [], barangays: [] })
const addrLoading = reactive({ regions: false, provinces: false, cities: false, barangays: false })

function psgcName(code, list) {
    return list.find((item) => item.code === code)?.name || ''
}

const composedAddress = computed(() => {
    const parts = [
        addr.street,
        psgcName(addr.barangay, addrOptions.barangays),
        psgcName(addr.city, addrOptions.cities),
        psgcName(addr.province, addrOptions.provinces),
        psgcName(addr.region, addrOptions.regions)
    ].filter(Boolean)
    return parts.join(', ')
})

async function psgcGet(path) {
    const res = await fetch(`${PSGC}${path}`)
    if (!res.ok) return []
    return res.json()
}

async function loadRegions() {
    if (addrOptions.regions.length) return
    addrLoading.regions = true
    try {
        addrOptions.regions = await psgcGet('/regions/')
    } finally {
        addrLoading.regions = false
    }
}

async function onRegionChange() {
    addr.province = ''
    addr.city = ''
    addr.barangay = ''
    addrOptions.provinces = []
    addrOptions.cities = []
    addrOptions.barangays = []
    if (!addr.region) return
    addrLoading.provinces = true
    try {
        const provinces = await psgcGet(`/regions/${addr.region}/provinces/`)
        addrOptions.provinces = provinces.length
            ? provinces
            : await psgcGet(`/regions/${addr.region}/districts/`)
    } finally {
        addrLoading.provinces = false
    }
}

async function onProvinceChange() {
    addr.city = ''
    addr.barangay = ''
    addrOptions.cities = []
    addrOptions.barangays = []
    if (!addr.province) return
    addrLoading.cities = true
    try {
        const cities = await psgcGet(`/provinces/${addr.province}/cities-municipalities/`)
        addrOptions.cities = cities.length
            ? cities
            : await psgcGet(`/districts/${addr.province}/cities-municipalities/`)
    } finally {
        addrLoading.cities = false
    }
}

async function onCityChange() {
    addr.barangay = ''
    addrOptions.barangays = []
    if (!addr.city) return
    addrLoading.barangays = true
    try {
        addrOptions.barangays = await psgcGet(`/cities-municipalities/${addr.city}/barangays/`)
    } finally {
        addrLoading.barangays = false
    }
}

function resetAddress() {
    addr.region = ''
    addr.province = ''
    addr.city = ''
    addr.barangay = ''
    addr.street = ''
    addrOptions.provinces = []
    addrOptions.cities = []
    addrOptions.barangays = []
}


/* ---- View / Delete state ---- */

const isViewModalOpen = ref(false)

const viewApplicantData = ref(null)


/* ---- Schedule Orientation state ---- */

const isScheduleModalOpen = ref(false)

const schedApplicantNo = ref(null)

const orientationDate = ref('')

const orientationTime = ref('')

const orientationRequestNo = ref('')

const requestsLoading = ref(false)


const anyModalOpen = computed(() =>
    isApplicantModalOpen.value ||
    isRequirementsModalOpen.value ||
    isHireModalOpen.value ||
    isViewModalOpen.value ||
    isScheduleModalOpen.value
)


function closeAllModals() {
    isApplicantModalOpen.value = false
    isRequirementsModalOpen.value = false
    isHireModalOpen.value = false
    isViewModalOpen.value = false
    isScheduleModalOpen.value = false

    openDropdown.value = null
}


/* All data comes from the backend; nothing is kept in localStorage. */
async function loadApplicants() {
    await Promise.all([loadApplicantPage(), loadScheduleCandidates()])
}

async function loadScheduleCandidates() {
    try {
        scheduleCandidates.value = await applicantsAPI.getAll({ view: 'schedule' })
    } catch (error) {
        console.error('Failed to load applicants for orientation:', error)
        scheduleCandidates.value = []
    }
}


/* Load schools from API for the school dropdown */
async function loadSchools() {
    try {
        schools.value = await schoolsAPI.getAll()
    } catch (error) {
        console.error('Failed to load schools:', error)
        schools.value = []
    }
}


/**
 * Save one applicant to the backend (POST if new,
 * PUT if it already has an id). Takes the whole object so each
 * field does not need to be handled one by one.
 * Returns the saved record on success.
 */
async function persist(applicant) {
    if (!applicant) return

    const saved = applicant.id
        ? await applicantsAPI.update(applicant.id, applicant)
        : await applicantsAPI.create(applicant)

    // Reload both lists from the server: a new applicant may belong on
    // another page, and accepting or confirming an orientation moves an
    // applicant into or out of the Schedule tab.
    await loadApplicants()

    return saved
}


function fullName(applicant) {
    return `${applicant.lastName || ''}, ${applicant.firstName || ''}` +
        (applicant.middleName ? ` ${applicant.middleName}` : '') +
        (applicant.suffix ? ` ${applicant.suffix}` : '')
}


function reqCount(applicant) {
    return (applicant.requirements || []).filter(Boolean).length
}


function statusInfo(applicant) {
    const count = reqCount(applicant)

    if (count < 6) {
        return {
            label: 'Incomplete',
            badgeClass: 'badge-warning'
        }
    }

    if (applicant.hired) {
        return {
            label: 'Hired',
            badgeClass: 'badge-success'
        }
    }

    if (applicant.accepted) {
        /* Already in the orientation flow: "For orientation" until it is
           marked done (orientation.confirmed), then "For hiring",
           so the applicant is ready to be hired. */
        return applicant.orientation && applicant.orientation.confirmed
            ? {
                label: 'For hiring',
                badgeClass: 'badge-primary'
            }
            : {
                label: 'For orientation',
                badgeClass: 'badge-info'
            }
    }

    if (applicant.rejected) {
        return {
            label: 'Rejected',
            badgeClass: 'badge-danger'
        }
    }

    return {
        label: 'Completed',
        badgeClass: 'badge-secondary'
    }
}


function toggleDropdown(applicantNo, event) {
    openDropdown.value =
        openDropdown.value === applicantNo
            ? null
            : applicantNo

    if (openDropdown.value === applicantNo) {
        const buttonRect = event.currentTarget.getBoundingClientRect()
        const menuWidth = 192

        dropdownStyle.value = {
            top: `${buttonRect.bottom + 6}px`,
            left: `${Math.max(8, buttonRect.right - menuWidth)}px`
        }
    }
}


function handleOutsideClick() {
    openDropdown.value = null
}


function closeActionPanels() {
    isHireModalOpen.value = false
    isViewModalOpen.value = false
    isScheduleModalOpen.value = false

    viewApplicantData.value = null
}


async function saveApplicant() {
    if (isSavingApplicant.value) return

    const value = (id) =>
        document.getElementById(id)?.value?.trim() || ''

    const firstName = value('firstName')
    const lastName = value('lastName')
    const schoolName = value('schoolName')
    const educationLevel = value('educationLevel')

    /* Required validation */
    if (!firstName) {
        await showAlert('Please enter the First Name.', 'Validation Error')
        return
    }

    if (!lastName) {
        await showAlert('Please enter the Last Name.', 'Validation Error')
        return
    }

    if (!schoolName) {
        await showAlert('Please select a School Name.', 'Validation Error')
        return
    }

    if (!addr.region || !addr.province || !addr.city) {
        await showAlert('Please select a region, province, and city or municipality.', 'Validation Error')
        return
    }

    /* The backend creates the applicant number, so numbers never
       clash, even after applicants are deleted. */
    const applicant = {
        applicantNo: '',

        firstName,
        middleName: value('middleName'),
        lastName,
        suffix: value('suffix'),
        email: value('email'),
        contactNumber: value('contactNumber'),
        houseAddress: composedAddress.value,
        schoolName,
        educationLevel,
        program: educationLevel || schoolName,
        coordName: value('coordName'),
        requiredHours: Number(value('requiredHours')) || 0,
        guardianName: value('guardianName'),
        guardianContact: value('guardianContact'),

        requirements: [false, false, false, false, false, false],

        accepted: false,
        rejected: false,
        hired: false,
        orientation: null,

        createdAt: new Date().toISOString()
    }

    isSavingApplicant.value = true

    try {
        const saved = await persist(applicant)

        /* Reset form */
        document.getElementById('ojtForm')?.reset()
        resetAddress()

        /* Reset the cascading Course/Strand state as well. */
        selectedSchoolName.value = ''
        selectedCourseStrand.value = ''
        courseStrandOptions.value = []

        isApplicantModalOpen.value = false

        await showAlert('Applicant saved successfully.', 'Success')

        return saved
    } catch (error) {
        console.error('Failed to save applicant:', error)
        await showAlert(getApiErrorMessage(error, 'Failed to save the applicant.'), 'Error')
        throw error
    } finally {
        isSavingApplicant.value = false
    }
}


/* ---- Requirements ---- */

function openRequirementsModal(applicant) {
    openDropdown.value = null

    reqModalApplicantNo.value = applicant.applicantNo

    const reqs =
        applicant.requirements ||
        [false, false, false, false, false, false]

    reqChecks.value = reqLabels.map((_, idx) => !!reqs[idx])

    isRequirementsModalOpen.value = true
}


function closeRequirementsModal() {
    isRequirementsModalOpen.value = false

    reqModalApplicantNo.value = null
}


async function saveRequirements() {
    const applicant = findApplicant(reqModalApplicantNo.value)

    if (!applicant) {
        closeRequirementsModal()
        return
    }

    applicant.requirements = [...reqChecks.value]

    persist(applicant)

    const count = reqCount(applicant)

    closeRequirementsModal()

    if (
        count === 6 &&
        !applicant.accepted &&
        !applicant.rejected
    ) {
        if (await blockIfMoaExpired(applicant)) return

        const confirmAccept = await showConfirm(
            'All requirements are completed for this applicant. Accept the applicant and move to scheduling?',
            'Accept Applicant'
        )

        if (confirmAccept) {
            applicant.accepted = true
            applicant.rejected = false

            try {
                await persist(applicant)
            } catch (error) {
                applicant.accepted = false
                await showAlert(
                    getApiErrorMessage(error, 'Failed to accept the applicant.'),
                    isMoaBlockedError(error) ? MOA_BLOCKED_TITLE : 'Accept Failed',
                    isMoaBlockedError(error) ? 'Understood' : 'OK'
                )
            }
        }
    }
}


/* ---- MOA check ---- */

/**
 * Interns cannot be accepted or hired from a school whose MOA has expired.
 * Shows the warning and returns true when the action must stop.
 * The API enforces the same rule (400 with code "MOA_EXPIRED").
 */
async function blockIfMoaExpired(applicant) {
    const school = findSchool(schools.value, applicant?.schoolName)
    if (!isMoaExpired(school)) return false

    await showAlert(moaBlockedMessage(school), MOA_BLOCKED_TITLE, 'Understood')
    return true
}

function isMoaBlockedError(error) {
    return error?.response?.data?.code === 'MOA_EXPIRED'
}


/* ---- Hire ---- */

async function openHire(applicant, presetData = {}) {
    if (!applicant) return

    closeActionPanels()

    if (await blockIfMoaExpired(applicant)) return

    hireApplicantNo.value = applicant.applicantNo
    hireRequestNo.value = applicant.requestNo || ''
    hireDate.value = presetData.date || ''
    // Use requiredHours directly (in hours), default to 480 hours (60 days * 8 hours)
    hireDuration.value = applicant.requiredHours > 0 ? applicant.requiredHours : 480
    hireExcludeFriday.value = true
    hireError.value = ''
    hireEstimate.value = null

    isHireModalOpen.value = true

    // The dropdown comes from the backend: only requests with open slots.
    try {
        availableRequests.value = await internRequestsAPI.available()
    } catch (error) {
        availableRequests.value = []
        hireError.value = getApiErrorMessage(error, 'Failed to load intern requests.')
    }

    refreshHireEstimate()
}


function closeHireModal() {
    isHireModalOpen.value = false

    hireApplicantNo.value = null
    hireRequestNo.value = ''
    hireDate.value = ''
    hireEstimate.value = null
    hireError.value = ''
}


/**
 * Asks the backend for the estimated start and end date.
 * This shows how "Exclude Fridays" changes the count.
 * Duration is converted from hours to working days (hours / 8).
 */
async function refreshHireEstimate() {
    if (!hireDate.value || isNaN(Date.parse(hireDate.value))) {
        hireEstimate.value = null
        return
    }

    // Convert hours to working days (8 hours per day)
    const durationDays = Math.ceil((Number(hireDuration.value) || 1) / 8)

    try {
        hireEstimate.value = await applicantsAPI.estimateDates({
            hireDate: hireDate.value,
            durationDays: durationDays,
            excludeFriday: hireExcludeFriday.value
        })
    } catch (error) {
        hireEstimate.value = null
        hireError.value = getApiErrorMessage(error, 'Failed to compute the OJT dates.')
    }
}

// Recalculate when the duration or the Friday toggle changes.
watch([hireDuration, hireExcludeFriday], () => {
    if (isHireModalOpen.value) refreshHireEstimate()
})


async function submitHire() {
    hireError.value = ''

    if (!hireRequestNo.value) {
        hireError.value = 'No applicant request assigned. Please assign one in Schedule Orientation first.'
        return
    }

    if (!hireDate.value || isNaN(Date.parse(hireDate.value))) {
        hireError.value = 'Please enter a valid hire date.'
        return
    }

    const applicant = findApplicant(hireApplicantNo.value)

    if (!applicant) {
        hireError.value = 'Applicant not found.'
        return
    }

    isHiring.value = true

    try {
        // The backend does the conversion: profile -> Intern profile,
        // works out the start/end date, and uses up a slot of the request.
        // Convert hours to working days (8 hours per day)
        const durationDays = Math.ceil((Number(hireDuration.value) || 1) / 8)
        const result = await applicantsAPI.hire(applicant.id, {
            requestId: Number(hireRequestNo.value),
            hireDate: hireDate.value,
            durationDays: durationDays,
            excludeFriday: hireExcludeFriday.value,
            office: applicant.orientation?.office || applicant.applicantOffice || '',
            remarks: applicant.remarks || ''
        })

        const accountLines = result.account?.emailed
            ? `\n\nA temporary password was emailed to ${result.account.email}. The intern can change it from Account > Security.`
            : (result.account?.warning ? `\n\nUser Account: ${result.account.warning}` : '')

        await showAlert(
            `${result.message}\n\n` +
            `Start Date: ${result.startDate}\n` +
            `End Date: ${result.endDate}` +
            accountLines,
            'Hire Successful'
        )

        await loadApplicants()
        closeHireModal()
    } catch (error) {
        if (isMoaBlockedError(error)) {
            closeHireModal()
            await showAlert(getApiErrorMessage(error), MOA_BLOCKED_TITLE, 'Understood')
            await loadSchools()
        } else {
            hireError.value = getApiErrorMessage(error, 'Failed to hire the applicant.')
        }
    } finally {
        isHiring.value = false
    }
}


/* ---- View / Delete ---- */

function viewApplicantDetails(applicant) {
    closeActionPanels()

    viewApplicantData.value = applicant

    isViewModalOpen.value = true
}


function closeViewModal() {
    isViewModalOpen.value = false

    viewApplicantData.value = null
}


function deleteApplicant(applicant) {
    if (!applicant?.id) return

    closeActionPanels()

    // Optimistic: remove the row from the list right away while the
    // backend deletes it. Put it back (with an alert) only if that fails.
    const index = applicants.value.findIndex((a) => a.id === applicant.id)
    if (index === -1) return

    const [removed] = applicants.value.splice(index, 1)

    applicantsAPI.delete(removed.id).then(
        // Reload so the page fills back up from the next one.
        () => loadApplicants()
    ).catch((error) => {
        const isPresent = applicants.value.some((a) => a.id === removed.id)
        if (!isPresent) {
            const at = Math.min(index, applicants.value.length)
            applicants.value.splice(at, 0, removed)
        }
        showAlert(getApiErrorMessage(error, 'Failed to delete the applicant.'), 'Error')
    })
}


/* ---- Schedule Orientation functions ---- */

async function loadAvailableRequests() {
    requestsLoading.value = true

    try {
        availableRequests.value = await internRequestsAPI.available()
    } catch (error) {
        console.error('Failed to load intern requests:', error)
        availableRequests.value = []
    } finally {
        requestsLoading.value = false
    }
}


function scheduleLabel(applicant) {
    const o = applicant.orientation

    if (!o || !o.date) return 'Not scheduled'

    return o.time ? `${o.date} ${o.time}` : o.date
}


async function openScheduleModal(applicant) {
    if (!applicant) return

    closeActionPanels()

    schedApplicantNo.value = applicant.applicantNo
    orientationDate.value = applicant.orientation?.date || ''
    orientationTime.value = applicant.orientation?.time || ''
    orientationRequestNo.value = applicant.requestNo || ''

    isScheduleModalOpen.value = true

    await loadAvailableRequests()
}


function closeScheduleModal() {
    isScheduleModalOpen.value = false

    schedApplicantNo.value = null
    orientationDate.value = ''
    orientationTime.value = ''
    orientationRequestNo.value = ''
}


async function saveSchedule() {
    const request = availableRequests.value.find(
        r => Number(r.id) === Number(orientationRequestNo.value)
    )

    if (!orientationDate.value || !request) {
        await showAlert('Please select a date and an applicant request.', 'Validation Error')
        return
    }

    const applicant = findApplicant(schedApplicantNo.value)

    if (!applicant) {
        closeScheduleModal()
        return
    }

    applicant.requestNo = request.id
    applicant.requestNoLabel = `#${request.id} - ${request.officeName}`
    applicant.applicantOffice = request.officeName
    applicant.orientation = {
        date: orientationDate.value,
        time: orientationTime.value,
        office: request.officeName,
        confirmed: applicant.orientation?.confirmed || false
    }

    persist(applicant)

    closeScheduleModal()
}


async function confirmOrientation(applicant) {
    if (!applicant || !applicant.orientation?.date) return

    const ok = await showConfirm(
        `Confirm orientation for ${applicant.lastName}, ${applicant.firstName}?`,
        'Confirm Orientation'
    )

    if (!ok) return

    applicant.orientation.confirmed = true

    persist(applicant)
}


watch(isApplicantModalOpen, (open) => {
    if (open) loadRegions()
})

onMounted(async () => {
    readTabFromUrl()
    await loadApplicants()
    await loadSchools()

    document.addEventListener('click', handleOutsideClick)
    window.addEventListener('hashchange', readTabFromUrl)
})


onBeforeUnmount(() => {
    document.removeEventListener('click', handleOutsideClick)
    window.removeEventListener('hashchange', readTabFromUrl)
})
</script>