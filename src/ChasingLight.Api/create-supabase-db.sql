-- ============================================================
-- 1. BẢNG PROFILES (Hồ sơ người chơi & Xếp hạng Global)
-- ============================================================
create table if not exists public.profiles (
  id UUID primary key references auth.users (id) on delete CASCADE,
  display_name VARCHAR(150),
  avatar_url TEXT,
  total_stars INT default 0 not null,
  updated_at TIMESTAMPTZ default CURRENT_TIMESTAMP not null
);

-- ============================================================
-- 2. TRIGGER TỰ ĐỘNG TẠO PROFILE KHI ĐĂNG KÝ (Google / Password)
-- ============================================================
create or replace function public.handle_new_user () RETURNS TRIGGER
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = public
as $$
BEGIN
    INSERT INTO public.profiles (id, display_name, avatar_url, total_stars, updated_at)
    VALUES (
        NEW.id,
        COALESCE(NEW.raw_user_meta_data->>'full_name', NEW.raw_user_meta_data->>'name', split_part(NEW.email, '@', 1)),
        NEW.raw_user_meta_data->>'avatar_url',
        0,
        CURRENT_TIMESTAMP
    );
    RETURN NEW;
END;
$$;

drop trigger IF exists on_auth_user_created on auth.users;

create trigger on_auth_user_created
after INSERT on auth.users for EACH row
execute FUNCTION public.handle_new_user ();

-- ============================================================
-- 3. BẢNG STAGES (Danh mục màn chơi & Độ khó)
-- ============================================================
create table if not exists public.stages (
  id UUID primary key, -- Giữ nguyên GUID từ StageAsset của Unity
  stage_number INT not null,
  difficulty SMALLINT not null default 0, -- 0: Easy, 1: Medium, 2: Hard
  created_at TIMESTAMPTZ default CURRENT_TIMESTAMP not null
);

-- ============================================================
-- 4. BẢNG USER_RECORDS (Kỷ lục theo màn)
-- ============================================================
create table if not exists public.user_records (
  user_id UUID not null references public.profiles (id) on delete CASCADE,
  stage_id UUID not null references public.stages (id) on delete CASCADE,
  best_time_seconds INT not null,
  best_step_count INT not null,
  stars_earned SMALLINT not null check (stars_earned between 1 and 3),
  updated_at TIMESTAMPTZ default CURRENT_TIMESTAMP not null,
  primary key (user_id, stage_id)
);

-- Index phục vụ Bảng xếp hạng theo từng màn
create index if not exists idx_user_records_stage_rank on public.user_records (
  stage_id,
  stars_earned desc,
  best_time_seconds asc,
  best_step_count asc
);

create index if not exists idx_profiles_global_rank on public.profiles (total_stars desc, updated_at asc);